using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// SPEC-TER-001 §14.12 caso 19 (IMP-6; IT-200, medido en IT-253): importación de 50,000 filas sobre una base poblada. Solo con <c>PLATAFORMA_VOLUMEN_IMPORTACION=1</c> (no en la CI).
/// Supuesto técnico para medir, no dato del cliente: 50,000 terceros ya cargados, con rol y contacto; el archivo actualiza 10,000 de ellos por su clave y crea 40,000.
/// No afirma tiempos: §14.9 no fija límite. La memoria es la residente del proceso de pruebas, que incluye al servidor en memoria y al cliente; no incluye la base.
/// Con <c>PLATAFORMA_VOLUMEN_SALIDA</c> cada cifra se anota además en ese archivo al momento. Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeImportacionDeTercerosPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ter/importaciones";
    private const int Existentes = 50_000;
    private const int Actualizadas = 10_000;
    private const int Filas = 50_000;
    private const int PlazoInternoEnSegundos = 540;

    [Fact(Timeout = 580_000)]
    public async Task CASO_19_IMP_6_importacion_de_50000_filas_sobre_base_poblada()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_IMPORTACION") != "1")
        {
            return;
        }

        var total = Stopwatch.StartNew();
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto,
            new Dictionary<string, string?>
            {
                ["Plataforma:Sesion:VidaAccesoMinutos"] = "600",
                ["Plataforma:Terceros:SegundosEntreImportaciones"] = "1",
            });
        // La simulación es síncrona (§14.9) y puede pasar de los 100 s que el cliente espera por omisión.
        e.Cliente.Timeout = TimeSpan.FromSeconds(PlazoInternoEnSegundos);
        var admin = await e.UsuarioAsync("admin", [.. EscenarioTerceros.Todos, "ter.tercero.importar"]);
        await PoblarAsync(e);
        Anotar($"Poblar {Existentes} terceros: {total.Elapsed.TotalSeconds:F0} s");
        var archivo = Archivo();
        Anotar($"Archivo: {Filas} filas, {archivo.Length / 1048576.0:F2} MB");

        using var fin = new CancellationTokenSource();
        long pico = 0;
        var muestreo = Task.Run(async () =>
        {
            using var proceso = Process.GetCurrentProcess();
            while (!fin.IsCancellationRequested)
            {
                proceso.Refresh();
                InterlockedMaximo(ref pico, proceso.WorkingSet64);
                await Task.Delay(250);
            }
        });
        try
        {
            Anotar($"Memoria antes: {Mb(Environment.WorkingSet):F0} MB");
            var reloj = Stopwatch.StartNew();
            var simulada = await EnviarAsync(e, admin, archivo, true, null);
            Anotar($"Simulacion: {reloj.Elapsed.TotalSeconds:F1} s, estado HTTP {(int)simulada.Estado}, memoria pico {Mb(Interlocked.Exchange(ref pico, 0)):F0} MB");
            Assert.True(simulada.Estado == HttpStatusCode.Created, Corto(simulada));
            Anotar($"Simulacion: errores {Numero(simulada, "filasConError")}, advertencias {Numero(simulada, "filasConAdvertencia")}, crear {Numero(simulada, "tercerosCreados")}, actualizar {Numero(simulada, "tercerosActualizados")}");
            Assert.Equal(0, Numero(simulada, "filasConError"));

            reloj.Restart();
            var enCola = await EnviarAsync(e, admin, archivo, false, simulada.Propiedad("huella"));
            Anotar($"Envio para aplicar: {reloj.Elapsed.TotalSeconds:F1} s, estado HTTP {(int)enCola.Estado}");
            Assert.True(enCola.Estado == HttpStatusCode.Accepted, Corto(enCola));
            var actual = enCola;
            var anotado = 0;
            while (actual.Propiedad("estado") == "procesando" && total.Elapsed.TotalSeconds < PlazoInternoEnSegundos)
            {
                await Task.Delay(2000);
                actual = await e.ObtenerAsync($"{Ruta}/{enCola.Propiedad("id")}?pagina=1&tamano=1", admin);
                var avance = Numero(actual, "avance");
                if (avance >= anotado + 10)
                {
                    anotado = avance;
                    Anotar($"Avance {avance} % a los {reloj.Elapsed.TotalSeconds:F0} s, memoria pico {Mb(Interlocked.Read(ref pico)):F0} MB");
                }
            }

            Anotar($"Aplicacion: {reloj.Elapsed.TotalSeconds:F0} s, estado {actual.Propiedad("estado")}, avance {Numero(actual, "avance")} %, memoria pico {Mb(Interlocked.Read(ref pico)):F0} MB");
            Assert.True(actual.Propiedad("estado") == "aplicada", $"No termino aplicada en el plazo: {Corto(actual)}");
            Assert.Equal((Filas - Actualizadas, Actualizadas), (Numero(actual, "tercerosCreados"), Numero(actual, "tercerosActualizados")));
            Assert.Equal(Existentes + Filas - Actualizadas, await e.ContarAsync("ter_tercero", "clave_externa IS NOT NULL"));
            Assert.Equal(0, await e.ContarAsync("ter_importacion", "contenido IS NOT NULL"));
            Anotar($"Total de la prueba: {total.Elapsed.TotalSeconds:F0} s");
        }
        finally
        {
            await fin.CancelAsync();
            await muestreo;
        }
    }

    private void Anotar(FormattableString texto)
    {
        var linea = "MEDIDA " + FormattableString.Invariant(texto);
        salida.WriteLine(linea);
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_SALIDA") is { Length: > 0 } ruta)
        {
            File.AppendAllText(ruta, linea + Environment.NewLine);
        }
    }

    private static void InterlockedMaximo(ref long destino, long valor)
    {
        if (valor > Interlocked.Read(ref destino))
        {
            _ = Interlocked.Exchange(ref destino, valor);
        }
    }

    private static double Mb(long bytes) => bytes / 1048576.0;

    private static int Numero(RespuestaHttp r, string campo) => r.Cuerpo.GetProperty(campo).GetInt32();

    private static string Corto(RespuestaHttp r) => r.Texto.Length > 600 ? r.Texto[..600] : r.Texto;

    private static string Nombre(string semilla)
    {
        var hex = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(semilla)));
        return hex[..8] + " " + hex[8..16];
    }

    private static byte[] Archivo()
    {
        var texto = new StringBuilder("clave_externa,nombre,tipo_persona,roles,identificador_fiscal,telefono,direccion_tipo,calle,codigo_postal\r\n");
        for (var i = 1; i <= Filas; i++)
        {
            var clave = i <= Actualizadas ? string.Create(CultureInfo.InvariantCulture, $"E-{i}") : string.Create(CultureInfo.InvariantCulture, $"N-{i}");
            var nombre = i <= Actualizadas ? NombreExistente(i) : Nombre(clave);
            _ = texto.Append(CultureInfo.InvariantCulture, $"{clave},{nombre},moral,cliente,VFI{i:000000}AA1,555{i:0000000},entrega,Calle {i},01000\r\n");
        }

        return Encoding.UTF8.GetBytes(texto.ToString());
    }

    private static string NombreExistente(int i) => Nombre(string.Create(CultureInfo.InvariantCulture, $"E-{i}"));

    private static async Task PoblarAsync(EscenarioDeSesion e)
    {
        const string Numeros = "WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000), s (i) AS (SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE b.i <= 50) ";
        // El mismo nombre que arma <see cref="Nombre"/>: dos trozos de la SHA-256 de la clave.
        const string NombreSql = "CONCAT(SUBSTR(SHA2(CONCAT('E-', s.i), 256), 1, 8), ' ', SUBSTR(SHA2(CONCAT('E-', s.i), 256), 9, 8))";
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var sql in new[]
        {
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, clave_externa, estado, nombre_busqueda, creado_en) "
            + $"{Numeros}SELECT UUID_TO_BIN(UUID(), 1), {empresa}, 'moral', {NombreSql}, CONCAT('E-', s.i), 'activo', {NombreSql}, UTC_TIMESTAMP(3) FROM s",
            "INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), empresa_id, id, 'cliente', creado_en, creado_en FROM ter_tercero WHERE empresa_id = {empresa} AND clave_externa IS NOT NULL",
            "INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, telefono, es_principal, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), empresa_id, id, nombre, CONCAT('556', LPAD(SUBSTR(clave_externa, 3), 7, '0')), 1, creado_en FROM ter_tercero WHERE empresa_id = {empresa} AND clave_externa IS NOT NULL",
            "ANALYZE TABLE ter_tercero, ter_tercero_rol, ter_contacto",
        })
        {
            await using var orden = new MySqlCommand(sql, conexion) { CommandTimeout = 300 };
            await orden.ExecuteNonQueryAsync();
        }
    }

    private static async Task<RespuestaHttp> EnviarAsync(EscenarioDeSesion e, string token, byte[] bytes, bool simular, string? huella)
    {
        using var contenido = new MultipartFormDataContent();
        contenido.Add(new ByteArrayContent(bytes), "archivo", "terceros.csv");
        contenido.Add(new StringContent(simular ? "true" : "false"), "simular");
        if (huella is not null)
        {
            contenido.Add(new StringContent(huella), "huella");
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, Ruta) { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
    }
}
