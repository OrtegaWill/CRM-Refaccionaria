using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Infraestructura;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>Entre la sucursal y la red simulada: deja reescribir el cuerpo de las respuestas de <c>/recuperacion</c> (sobre ajeno, IT-649).</summary>
internal sealed class ReescrituraDeRecuperacion(HttpMessageHandler red) : DelegatingHandler(red)
{
    public Func<int, string, string>? Reescribir { get; set; }

    public int Paginas { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var respuesta = await base.SendAsync(request, cancellationToken);
        if (!request.RequestUri!.AbsolutePath.EndsWith("/recuperacion", StringComparison.Ordinal))
        {
            return respuesta;
        }

        Paginas++;
        if (Reescribir is null)
        {
            return respuesta;
        }

        Stream contenido = await respuesta.Content.ReadAsStreamAsync(cancellationToken);
        if (respuesta.Content.Headers.ContentEncoding.Contains("gzip"))
        {
            contenido = new System.IO.Compression.GZipStream(contenido, System.IO.Compression.CompressionMode.Decompress);
        }

        using var lector = new StreamReader(contenido);
        var texto = Reescribir(Paginas, await lector.ReadToEndAsync(cancellationToken));
        var nueva = new HttpResponseMessage(respuesta.StatusCode) { Content = new StringContent(texto, Encoding.UTF8, "application/json"), RequestMessage = request };
        respuesta.Dispose();
        return nueva;
    }
}

/// <summary>
/// IT-649 (SPEC-SYN-002 §8.9 punto 3; parte de CP-SYN-68): la sucursal restaurada baja del central lo que perdió y lo guarda en su bandeja de entrada
/// sin aplicarlo: comando <c>recuperar-del-central</c>. Páginas sin faltantes ni repetidos, reanudable sin duplicar, página con sobre ajeno sin guardar y
/// sin eco a la bandeja de salida. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class RecuperacionEnLaSucursalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed class Escenario : IAsyncDisposable
    {
        public required EscenarioCentral Central { get; init; }

        public required EscenarioDeSesion Sucursal { get; init; }

        public required ReescrituraDeRecuperacion Red { get; init; }

        public required string Archivo { get; init; }

        public Task<long> EnSucursalAsync(string sql) => Sucursal.ConsultarEscalarAsync<long>(sql);

        public async Task<string> EnCentralTextoAsync(string sql) => Convert.ToString(await Central.EscalarAsync(sql), CultureInfo.InvariantCulture) ?? string.Empty;

        public async Task<T> EnAlcanceAsync<T>(Func<IServiceProvider, Task<T>> trabajo)
        {
            await using var alcance = Sucursal.Servicios.CreateAsyncScope();
            return await trabajo(alcance.ServiceProvider);
        }

        public Task<ResultadoDeRecuperacion> RecuperarAsync() => EnAlcanceAsync(p => p.GetRequiredService<RecuperarDelCentral>().EjecutarAsync(CancellationToken.None));

        public async ValueTask DisposeAsync()
        {
            Sucursal.Dispose();
            await Central.DisposeAsync();
            File.Delete(Archivo);
        }
    }

    private static async Task<Escenario> CrearAsync(MySqlDesechable mysql)
    {
        var c = await EscenarioCentral.CrearAsync(mysql, RutaDeMigracionesDelProducto);
        var red = new ReescrituraDeRecuperacion(c.Red);
        var archivo = Path.Combine(Path.GetTempPath(), "it649-" + Guid.NewGuid().ToString("N") + ".key");
        var s = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioDeSesion.CrearAsync(
            mysql, RutaDeMigracionesDelProducto,
            new Dictionary<string, string?>
            {
                ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = archivo,
                ["Plataforma:Sincronizacion:Enlace:EnvioAutomatico"] = "false",
                ["Plataforma:Sincronizacion:Enlace:EventosPorLote"] = "3",
            },
            servicios: x => x.AddSingleton<IManejadorDelCentral>(new ManejadorDePrueba(red))));
        var codigo = await c.CodigoAsync(EscenarioDeSesion.SucursalId);
        await using (var alcance = s.Servicios.CreateAsyncScope())
        {
            var enlace = await alcance.ServiceProvider.GetRequiredService<EnlazarSucursal>().EjecutarAsync(EscenarioCentral.Url, codigo.Codigo, CancellationToken.None);
            Assert.True(enlace.EsCorrecto, enlace.Error?.Codigo);
        }

        return new Escenario { Central = c, Sucursal = s, Red = red, Archivo = archivo };
    }

    /// <summary>
    /// <paramref name="cuantos"/> eventos ficticios suben al central; luego se «restaura» el respaldo que solo tenía los <paramref name="respaldo"/> primeros
    /// (enviados) y se corre <c>nueva-epoca</c>: el corte queda en (1, respaldo).
    /// </summary>
    private static async Task RestauradaAsync(Escenario e, int cuantos, int respaldo)
    {
        await e.Sucursal.EjecutarAsync(
            "INSERT INTO syn_bandeja_salida (id, empresa_id, sucursal_id, secuencia, operacion_id, tipo, version_tipo, cuerpo, ocurrio_en, estado, intentos, epoca) "
            + $"WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {cuantos}) "
            + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7649-8000-', LPAD(HEX(i), 12, '0'))), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), i, "
            + "UUID_TO_BIN(CONCAT('00000000-0000-7649-9000-', LPAD(HEX(i), 12, '0'))), 'pruebar.evento.ficticio', 1, "
            + "JSON_OBJECT('n', i, 'importe', 2417.63), '2026-11-30 11:00:00.000', 'pendiente', 0, 1 FROM n; "
            + $"INSERT INTO syn_bandeja_contador (sucursal_id, ultima_secuencia) VALUES (UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), {cuantos}) AS n "
            + "ON DUPLICATE KEY UPDATE ultima_secuencia = n.ultima_secuencia");
        for (var vuelta = 0; vuelta < cuantos && Convert.ToInt64(await e.Central.EscalarAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"), CultureInfo.InvariantCulture) < cuantos; vuelta++)
        {
            _ = await e.EnAlcanceAsync(p => p.GetRequiredService<EnviarAlCentral>().EjecutarAsync(CancellationToken.None));
        }

        Assert.Equal(cuantos, Convert.ToInt64(await e.Central.EscalarAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"), CultureInfo.InvariantCulture));
        await e.Sucursal.EjecutarAsync(
            $"DELETE FROM syn_bandeja_salida WHERE secuencia > {respaldo}; UPDATE syn_enlace SET recibido_hasta = {respaldo}, aplicado_hasta = {respaldo}; "
            + $"UPDATE syn_bandeja_contador SET ultima_secuencia = {respaldo}");
        var r = await e.EnAlcanceAsync(p => p.GetRequiredService<AbrirEpocaNueva>().EjecutarAsync(null, CancellationToken.None));
        Assert.Equal(2, r.Nueva);
    }

    private const string IdsEnSucursal = "SELECT COALESCE(GROUP_CONCAT(BIN_TO_UUID(id), ':', epoca, ':', secuencia, ':', HEX(resumen) ORDER BY epoca, secuencia), '') FROM syn_bandeja_entrada";

    private static string IdsEnCentral(int desde) =>
        "SELECT GROUP_CONCAT(BIN_TO_UUID(id), ':', epoca, ':', secuencia, ':', HEX(resumen) ORDER BY epoca, secuencia) FROM syn_bandeja_entrada WHERE secuencia > "
        + desde.ToString(CultureInfo.InvariantCulture);

    [Fact(Timeout = 180_000)]
    public async Task IT649_CP_SYN_68_dos_paginas_se_guardan_sin_faltantes_ni_repetidos_sin_eco_y_repetir_no_duplica()
    {
        await using var e = await CrearAsync(MySql);
        await RestauradaAsync(e, 6, 2);
        var salida = await e.Sucursal.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(BIN_TO_UUID(id), estado, epoca, secuencia ORDER BY id) FROM syn_bandeja_salida");

        var r = await e.RecuperarAsync();

        // Corte (1, 2): llegan 3 a 6 en dos páginas de 3 y 1, en orden, con el mismo id y resumen que el central (mutación 1).
        Assert.Equal(new ResultadoDeRecuperacion(FinDeRecuperacion.Completa, 4, 1, 2), r);
        Assert.Equal(2, e.Red.Paginas);
        Assert.Equal(await e.EnCentralTextoAsync(IdsEnCentral(2)), await e.Sucursal.ConsultarEscalarAsync<string>(IdsEnSucursal));
        Assert.Equal(4, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'recibido' AND epoca = 1 AND aplicado_en IS NULL"));
        Assert.Equal(1, await e.EnSucursalAsync(
            "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'recuperacion' AND JSON_EXTRACT(valores_nuevos, '$.total') = 4"));

        // Sin eco: la bandeja de salida no cambió y la vuelta siguiente no sube nada viejo (mutación 5).
        Assert.Equal(salida, await e.Sucursal.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(BIN_TO_UUID(id), estado, epoca, secuencia ORDER BY id) FROM syn_bandeja_salida"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'pendiente'"));

        // Repetir: sigue desde (1, 6), no duplica ni falla (mutación 3).
        var otra = await e.RecuperarAsync();
        Assert.Equal(new ResultadoDeRecuperacion(FinDeRecuperacion.Completa, 0, 1, 6), otra);
        Assert.Equal(4, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
    }

    [Theory(Timeout = 180_000)]
    [InlineData("empresaId")]
    [InlineData("sucursalId")]
    [InlineData("organizacionId")]
    public async Task IT649_5_una_pagina_con_un_sobre_ajeno_no_se_guarda_y_al_reanudar_sigue_desde_lo_guardado(string campo)
    {
        await using var e = await CrearAsync(MySql);
        await RestauradaAsync(e, 8, 2);

        // La segunda página (6, 7, 8) trae su último sobre con otra identidad: las páginas anteriores se quedan, esa no entra ni a medias (mutaciones 2 y 4).
        e.Red.Reescribir = (pagina, texto) =>
        {
            if (pagina != 2)
            {
                return texto;
            }

            var nodo = JsonNode.Parse(texto)!;
            nodo["eventos"]![2]![campo] = "00000000-0000-7649-8000-0000000000ee";
            return nodo.ToJsonString();
        };
        var ajena = await e.RecuperarAsync();
        Assert.Equal(FinDeRecuperacion.SobreAjeno, ajena.Fin);
        Assert.Equal(3, ajena.Guardados);
        Assert.Equal(3, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(5, await e.EnSucursalAsync("SELECT MAX(secuencia) FROM syn_bandeja_entrada"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'recuperacion'"));

        // Red cortada en la página siguiente: nada nuevo; al volver la red, sigue desde (1, 5) y termina sin duplicar.
        e.Red.Reescribir = null;
        e.Central.Red.CortarSi = m => m.RequestUri!.AbsolutePath.EndsWith("/recuperacion", StringComparison.Ordinal);
        var cortada = await e.RecuperarAsync();
        Assert.Equal((FinDeRecuperacion.Falla, 0L, 1, 5L), (cortada.Fin, cortada.Guardados, cortada.DesdeEpoca, cortada.DesdeSecuencia));
        e.Central.Red.CortarSi = null;
        var completa = await e.RecuperarAsync();
        Assert.Equal(new ResultadoDeRecuperacion(FinDeRecuperacion.Completa, 3, 1, 5), completa);
        Assert.Equal(await e.EnCentralTextoAsync(IdsEnCentral(2)), await e.Sucursal.ConsultarEscalarAsync<string>(IdsEnSucursal));
    }

    private static async Task<(int Salida, string Texto, string Errores)> CorrerAsync(Escenario e, params string[] args)
    {
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(args, salida, errores, constructor =>
        {
            constructor.Environment.EnvironmentName = "Production";
            constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = e.Sucursal.Cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
                ["Plataforma:Sincronizacion:Enlace:EnvioAutomatico"] = "false",
                ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = e.Archivo,
            });
            _ = constructor.Services.AddSingleton<IManejadorDelCentral>(new ManejadorDePrueba(e.Red));
        });
        return (codigo, salida.ToString(), errores.ToString());
    }

    [Fact(Timeout = 180_000)]
    public async Task IT649_6_comando_sin_epoca_nueva_no_hace_nada_y_tras_restaurar_guarda_lo_perdido()
    {
        await using var e = await CrearAsync(MySql);

        var sinEpoca = await CorrerAsync(e, "recuperar-del-central");
        Assert.True(sinEpoca.Salida == 0, sinEpoca.Errores + sinEpoca.Texto);
        Assert.Contains("no tiene época nueva", sinEpoca.Texto, StringComparison.Ordinal);
        Assert.Equal(0, e.Red.Paginas);
        Assert.Equal(ComandosDelServidor.UsoIncorrecto, (await CorrerAsync(e, "recuperar-del-central", "--epoca", "3")).Salida);

        await RestauradaAsync(e, 4, 1);
        var r = await CorrerAsync(e, "recuperar-del-central");
        Assert.True(r.Salida == 0, r.Errores + r.Texto);
        Assert.Contains("3 eventos guardados", r.Texto, StringComparison.Ordinal);
        Assert.Equal(await e.EnCentralTextoAsync(IdsEnCentral(1)), await e.Sucursal.ConsultarEscalarAsync<string>(IdsEnSucursal));

        // Una respuesta que manda seguir hacia atrás: sale con 1; la página buena anterior se queda y no queda bitácora nueva.
        await e.Sucursal.EjecutarAsync("DELETE FROM syn_bandeja_entrada");
        e.Red.Reescribir = (_, texto) => texto.Replace("\"siguiente\":null", "\"siguiente\":{\"epoca\":0,\"secuencia\":0}", StringComparison.Ordinal);
        var atras = await CorrerAsync(e, "recuperar-del-central");
        Assert.Equal(1, atras.Salida);
        Assert.Equal(3, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'recuperacion'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT649_6_sin_enlace_el_comando_no_hace_nada()
    {
        using var s = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(["recuperar-del-central"], salida, errores, constructor =>
        {
            constructor.Environment.EnvironmentName = "Production";
            constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = s.Cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
                ["Plataforma:Sincronizacion:Enlace:EnvioAutomatico"] = "false",
            });
        });
        Assert.True(codigo == 0, errores.ToString());
        Assert.Contains("Sin enlace", salida.ToString(), StringComparison.Ordinal);
        Assert.Equal(0L, await s.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_bandeja_entrada"));
    }
}
