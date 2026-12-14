using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// SPEC-AUT-001 §5.1, carga en segundo plano (IT-048, parte 3c; DEC-156): con una carga de unas 100,000 filas en marcha, la búsqueda sigue por debajo de un segundo y una captura manual no espera más
/// de dos (los bloqueos duran un lote, no la carga). Solo corre con <c>PLATAFORMA_VOLUMEN_AUT=1</c>, fuera de la integración continua. Todo dato es inventado.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeCargaEnSegundoPlanoPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/aut/versiones";

    private static byte[] Paquete()
    {
        var modelos = new StringBuilder("marca,clave,nombre\n");
        var configs = new StringBuilder("marca,modelo,anio,motor,region\n");
        for (var m = 0; m < 200; m++)
        {
            _ = modelos.Append("MARCA-CARGA,MOD-").Append(m).Append(",Modelo de prueba ").Append(m).Append('\n');
            for (var a = 2010; a < 2015; a++)
            {
                _ = configs.Append("MARCA-CARGA,MOD-").Append(m).Append(',').Append(a).Append(",Motor de prueba A,MX\n");
            }
        }

        var partes = new StringBuilder("numero,tipoParte,marcaParte,descripcion\n");
        var apps = new StringBuilder("numeroParte,marca,modelo,anio,motor,region,posicion,lado,fuente,nota\n");
        for (var p = 0; p < 100; p++)
        {
            _ = partes.Append("CAR-").Append(1000 + p).Append(",TIPO-CARGA,,Parte de prueba\n");
            for (var m = 0; m < 200; m++)
            {
                for (var a = 2010; a < 2015; a++)
                {
                    _ = apps.Append("CAR-").Append(1000 + p).Append(",MARCA-CARGA,MOD-").Append(m).Append(',').Append(a).Append(",Motor de prueba A,MX,delantera,ambos,Fuente de prueba,\n");
                }
            }
        }

        var entradas = new (string, string)[]
        {
            ("marcas.csv", "clave,nombre\nMARCA-CARGA,Marca de prueba\n"), ("modelos.csv", modelos.ToString()), ("configuraciones.csv", configs.ToString()),
            ("tiposParte.csv", "clave,nombre,nivel,padre,dependeDeMotor\nTIPO-CARGA,Tipo de prueba,tipo,,true\n"), ("partes.csv", partes.ToString()), ("aplicaciones.csv", apps.ToString()),
        };
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, true))
        {
            foreach (var (nombre, texto) in entradas)
            {
                using var flujo = zip.CreateEntry(nombre).Open();
                flujo.Write(Encoding.UTF8.GetBytes(texto));
            }
        }

        return memoria.ToArray();
    }

    private static (double Mediana, double Maximo) Resumen(List<double> ms)
    {
        var o = ms.Order().ToList();
        return (o[o.Count / 2], o[^1]);
    }

    [Fact(Timeout = 1_500_000)]
    public async Task NFR_AUT_la_busqueda_y_la_captura_manual_no_esperan_a_la_carga_de_cien_mil_filas()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_AUT") != "1")
        {
            return;
        }

        var ajustes = new Dictionary<string, string?>
        {
            ["Plataforma:Sesion:VidaAccesoMinutos"] = "600",
            ["Automotriz:Paquete:SegundosEntreRevisiones"] = "1",
        };
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes);
        var admin = await e.AdminAutAsync();

        // Datos manuales previos: una parte y 60 configuraciones distintas, una por captura.
        var marca = await e.MarcaAsync("MARCA-MANUAL", "Marca manual", EscenarioDeSesion.EmpresaId);
        var modelo = await e.ModeloAsync(marca, "MOD-MANUAL", "Modelo manual", EscenarioDeSesion.EmpresaId);
        var configuraciones = new List<Guid>();
        for (var i = 0; i < 60; i++)
        {
            configuraciones.Add(await e.ConfiguracionAsync(modelo, 2000 + i, "Motor manual", EscenarioDeSesion.EmpresaId));
        }

        var tipo = await e.TipoParteAsync("TIPO-MANUAL", "tipo", true, empresa: EscenarioDeSesion.EmpresaId);
        var parte = await e.ParteAsync("MAN-0001", "MAN0001", tipo, EscenarioDeSesion.EmpresaId);

        var zip = Paquete();
        using var contenido = new MultipartFormDataContent { { new ByteArrayContent(zip), "archivo", "paquete-de-prueba.zip" }, { new StringContent("1"), "numero" } };
        using var peticion = new HttpRequestMessage(HttpMethod.Post, Ruta) { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + admin);
        var carga = await e.Cliente.SendAsync(peticion);
        var texto = await carga.Content.ReadAsStringAsync();
        Assert.True(carga.StatusCode == HttpStatusCode.Accepted, texto);
        var id = JsonElement.Parse(texto).GetProperty("id").GetString()!;
        var total = JsonElement.Parse(texto).GetProperty("totalFilas").GetInt32();

        var busquedas = new List<double>();
        var capturas = new List<double>();
        long memoriaMaxima = 0;
        var estado = "cargando";
        var inicio = Stopwatch.StartNew();
        for (var vuelta = 0; estado == "cargando" && inicio.Elapsed < TimeSpan.FromMinutes(20); vuelta++)
        {
            var reloj = Stopwatch.StartNew();
            var b = await e.ObtenerAsync("/api/v1/aut/busqueda?q=MAN-0001", admin);
            busquedas.Add(reloj.Elapsed.TotalMilliseconds);
            Assert.Equal(HttpStatusCode.OK, b.Estado);

            if (vuelta % 5 == 4 && capturas.Count < configuraciones.Count)
            {
                reloj.Restart();
                var c = await e.PublicarAsync(
                    "/api/v1/aut/aplicaciones", admin,
                    new { parteReferenciaId = parte, configuracionId = configuraciones[capturas.Count], posicion = "delantera", lado = "ambos", fuente = "Fuente de prueba", nota = "Nota de prueba" });
                capturas.Add(reloj.Elapsed.TotalMilliseconds);
                c.Es(HttpStatusCode.Created);
            }

            memoriaMaxima = Math.Max(memoriaMaxima, Process.GetCurrentProcess().WorkingSet64);
            if (vuelta % 10 == 0)
            {
                estado = (await e.ObtenerAsync($"{Ruta}/{id}", admin)).Cuerpo.GetProperty("estado").GetString()!;
            }
        }

        estado = (await e.ObtenerAsync($"{Ruta}/{id}", admin)).Cuerpo.GetProperty("estado").GetString()!;
        var (mb, xb) = Resumen(busquedas);
        var (mc, xc) = Resumen(capturas);
        using var proceso = Process.GetCurrentProcess();
        salida.WriteLine($"Carga de {total} filas, estado {estado}, en {inicio.Elapsed.TotalSeconds:0} s");
        salida.WriteLine($"Búsqueda ({busquedas.Count}): mediana {mb:0.0} ms, máximo {xb:0.0} ms");
        salida.WriteLine($"Captura manual ({capturas.Count}): mediana {mc:0.0} ms, máximo {xc:0.0} ms");
        salida.WriteLine($"Memoria del proceso: máxima muestreada {memoriaMaxima / 1048576} MB, pico {proceso.PeakWorkingSet64 / 1048576} MB");

        Assert.Equal("validada", estado);
        Assert.True(capturas.Count >= 5, "Pocas capturas durante la carga.");
        Assert.True(xb < 1000, $"La búsqueda tardó {xb:0} ms.");
        Assert.True(xc < 2000, $"Una captura manual esperó {xc:0} ms.");
    }
}
