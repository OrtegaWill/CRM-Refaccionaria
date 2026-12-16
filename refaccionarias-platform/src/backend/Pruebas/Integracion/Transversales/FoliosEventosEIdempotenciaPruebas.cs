using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// SPEC-CORE-002 §6.2, §6.3 y §10 (IT-021, pasos 1 y 2): folios sin duplicados en concurrencia, idempotencia con cuerpo igual y distinto,
/// y el evento de la bandeja de salida, que solo existe si la operación se confirmó y cuya secuencia no tiene huecos (ADR-009, ADR-011,
/// BR-CORE-006). Todo contra el anfitrión real y MySQL.
/// </summary>
public sealed class FoliosEventosEIdempotenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private async Task<(EscenarioDeSesion Escenario, string Admin)> EscenarioConSerieAsync(string prefijo = "D-")
    {
        var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (_, _, admin) = await e.AdminCore002Async();
        var serie = await e.PublicarAsync("/api/v1/core/series", admin, new { tipoDocumento = ModuloTransversalesPrueba.TipoDeFolio, prefijo, siguiente = 1, longitud = 6 });
        Assert.Equal(HttpStatusCode.Created, serie.Estado);
        return (e, admin);
    }

    private static Task<RespuestaHttp> Documento(EscenarioDeSesion e, string token, bool falla = false, string? clave = null) =>
        e.EnviarAsync(HttpMethod.Post, "/api/v1/pruebat/documento", token, new { falla }, EscenarioDeSesion.LaDeDesarrollo, clave is null ? [] : [("Idempotency-Key", clave)]);

    /// <summary>Cada inicio de sesión publica <c>core.sesion.registrada</c> (IT-690): las cuentas de eventos de esta clase no lo incluyen.</summary>
    private const string SinEventosDeSesion = "tipo <> 'core.sesion.registrada'";

    /// <summary>La última secuencia usada en la sucursal: los eventos de la operación que sigue empiezan en la siguiente.</summary>
    private static Task<long> UltimaSecuenciaAsync(EscenarioDeSesion e) =>
        e.ConsultarEscalarAsync<long>($"SELECT COALESCE(MAX(secuencia), 0) FROM syn_bandeja_salida WHERE sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')");

    /// <summary>Las secuencias de los eventos de la prueba (sin los de inicio de sesión). Además comprueba que la bandeja completa no tenga huecos: 1..N.</summary>
    private static async Task<IReadOnlyList<long>> SecuenciasAsync(EscenarioDeSesion e)
    {
        var todas = await LeerSecuenciasAsync(e, "SELECT secuencia FROM syn_bandeja_salida ORDER BY secuencia");
        Assert.Equal(Enumerable.Range(1, todas.Count).Select(n => (long)n), todas);
        return await LeerSecuenciasAsync(e, $"SELECT secuencia FROM syn_bandeja_salida WHERE {SinEventosDeSesion} ORDER BY secuencia");
    }

    private static async Task<List<long>> LeerSecuenciasAsync(EscenarioDeSesion e, string sql)
    {
        var filas = new List<long>();
        await using var conexion = new MySqlConnector.MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlConnector.MySqlCommand(sql, conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            filas.Add(lector.GetInt64(0));
        }

        return filas;
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT021_3_cincuenta_documentos_desde_cinco_conexiones_reciben_folios_consecutivos_sin_duplicados()
    {
        var (e, _) = await EscenarioConSerieAsync();
        using var _e = e;
        var (_, token) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));
        var b = await UltimaSecuenciaAsync(e);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 5).Select(numero => Task.Run(async () =>
        {
            var propias = new List<RespuestaHttp>();
            for (var i = 0; i < 10; i++)
            {
                propias.Add(await Documento(e, token));
            }

            return propias;
        })));

        var folios = respuestas.SelectMany(r => r).Select(r =>
        {
            Assert.Equal(HttpStatusCode.Created, r.Estado);
            return r.Propiedad("folio")!;
        }).ToList();
        Assert.Equal(50, folios.Distinct().Count());
        Assert.Equal(Enumerable.Range(1, 50).Select(n => $"D-{n:D6}"), folios.Order(StringComparer.Ordinal));
        Assert.Equal(51, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio"));
        Assert.Equal(Enumerable.Range(1, 50).Select(n => b + n), await SecuenciasAsync(e));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT021_6_el_evento_solo_existe_si_la_operacion_se_confirmo_y_la_secuencia_no_tiene_huecos_con_concurrencia()
    {
        var (e, _) = await EscenarioConSerieAsync();
        using var _e = e;
        var (_, token) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));

        var b = await UltimaSecuenciaAsync(e);

        // Veinte peticiones a la vez: la mitad se revierte al final de la operación, después de asignar folio y publicar el evento.
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(() => Documento(e, token, falla: i % 2 == 1))));

        var buenas = respuestas.Where(r => r.Estado == HttpStatusCode.Created).ToList();
        Assert.Equal(10, buenas.Count);
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado));
        Assert.Equal(Enumerable.Range(1, 10).Select(n => b + n), await SecuenciasAsync(e));
        Assert.Equal(Enumerable.Range(1, 10).Select(n => $"D-{n:D6}"), buenas.Select(r => r.Propiedad("folio")!).Order(StringComparer.Ordinal));
        Assert.Equal(11, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio"));
        Assert.Equal(10, await e.ContarAsync("syn_bandeja_salida", "estado = 'pendiente' AND tipo = 'pruebat.documento.creado' AND version_tipo = 1"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT021_6_veinte_publicaciones_concurrentes_sin_lock_de_folio_con_la_mitad_revertida_dejan_la_secuencia_1_a_10_sin_huecos_ni_duplicados()
    {
        var (e, _) = await EscenarioConSerieAsync();
        using var _e = e;
        const int Conexiones = 5;
        const int Publicaciones = 20;
        // Barrera: todas las transacciones abren y reservan su secuencia a la vez; nada más las serializa que la propia bandeja.
        using var barrera = new Barrier(Conexiones);
        var siguiente = -1;
        var b = await UltimaSecuenciaAsync(e);

        await Task.WhenAll(Enumerable.Range(0, Conexiones).Select(numero => Task.Run(async () =>
        {
            var primera = true;
            int i;
            while ((i = Interlocked.Increment(ref siguiente)) < Publicaciones)
            {
                if (primera)
                {
                    barrera.SignalAndWait(TimeSpan.FromSeconds(30));
                    primera = false;
                }

                await e.EnOperacionAsync(async s =>
                {
                    var operacion = s.GetRequiredService<Plataforma.Compartido.Datos.IConexionOperacion>();
                    var eventos = s.GetRequiredService<IEventos>();
                    var revertir = i % 2 == 1;
                    var resultado = await operacion.EjecutarAsync(
                        async ct =>
                        {
                            _ = await eventos.PublicarAsync(
                                new EventoNuevo(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "prueba.evento.publicado", 1, "{}", DateTimeOffset.UtcNow), ct);
                            await Task.Delay(20, ct);
                            return revertir ? Resultado.Fallo(new ErrorRegla("prueba.revertir", "Se revierte a propósito.")) : Resultado.Correcto();
                        },
                        CancellationToken.None);
                    Assert.Equal(!revertir, resultado.EsCorrecto);
                    return 0;
                });
            }
        })));

        Assert.Equal(Enumerable.Range(1, 10).Select(n => b + n), await SecuenciasAsync(e));
        Assert.Equal(b + 10, await e.ConsultarEscalarAsync<long>("SELECT ultima_secuencia FROM syn_bandeja_contador"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_publicar_un_evento_sin_transaccion_en_curso_es_un_error_y_no_escribe_nada()
    {
        var (e, _) = await EscenarioConSerieAsync();
        using var _e = e;

        await e.EnOperacionAsync(async s =>
        {
            var eventos = s.GetRequiredService<IEventos>();
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                eventos.PublicarAsync(new EventoNuevo(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "ven.documento.confirmado", 1, "{}", DateTimeOffset.UtcNow), CancellationToken.None));
            return 0;
        });

        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", SinEventosDeSesion));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_la_misma_clave_con_el_mismo_cuerpo_devuelve_la_misma_respuesta_sin_repetir_la_operacion()
    {
        var (e, _) = await EscenarioConSerieAsync();
        using var _e = e;
        var (_, token) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));

        var primera = await Documento(e, token, clave: "venta-1");
        var repetida = await Documento(e, token, clave: "venta-1");

        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        Assert.Equal(primera.Estado, repetida.Estado);
        Assert.Equal(primera.Texto, repetida.Texto);
        Assert.Equal("D-000001", repetida.Propiedad("folio"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", SinEventosDeSesion));
        Assert.Equal(1, await e.ContarAsync("core_idempotencia"));

        // Otro usuario con la misma clave no ve la respuesta del primero: la clave vale por usuario.
        var (_, otro) = await e.UsuarioConLimitesAsync("otro", (ModuloTransversalesPrueba.CrearDocumento, null));
        Assert.Equal("D-000002", (await Documento(e, otro, clave: "venta-1")).Propiedad("folio"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_la_misma_clave_con_otro_cuerpo_responde_422_y_no_ejecuta_nada()
    {
        var (e, _) = await EscenarioConSerieAsync();
        using var _e = e;
        var (_, token) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));
        _ = await Documento(e, token, clave: "venta-2");

        var distinto = await Documento(e, token, falla: true, clave: "venta-2");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, distinto.Estado);
        Assert.Equal("core.idempotencia.cuerpo_distinto", distinto.Codigo);
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", SinEventosDeSesion));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_una_respuesta_de_error_definitiva_tambien_se_guarda_y_se_devuelve_sin_ejecutar_otra_vez()
    {
        var (e, _) = await EscenarioConSerieAsync();
        using var _e = e;
        var (_, token) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));

        var primera = await Documento(e, token, falla: true, clave: "venta-3");
        var repetida = await Documento(e, token, falla: true, clave: "venta-3");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, primera.Estado);
        Assert.Equal(primera.Texto, repetida.Texto);
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", SinEventosDeSesion));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT021_3_cinco_peticiones_simultaneas_con_la_misma_clave_ejecutan_la_operacion_una_sola_vez()
    {
        var (e, _) = await EscenarioConSerieAsync();
        using var _e = e;
        var (_, token) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => Documento(e, token, clave: "doble-clic"))));

        Assert.All(respuestas, r =>
        {
            Assert.Equal(HttpStatusCode.Created, r.Estado);
            Assert.Equal("D-000001", r.Propiedad("folio"));
        });
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", SinEventosDeSesion));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_la_clave_vale_24_horas_y_una_clave_mal_formada_es_una_peticion_mal_formada()
    {
        var (e, _) = await EscenarioConSerieAsync();
        using var _e = e;
        var (_, token) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));
        _ = await Documento(e, token, clave: "venta-4");

        e.Reloj.Avanzar(TimeSpan.FromHours(23));
        token = await e.TokenDeAsync("capturista"); // la sesión de diez horas ya venció
        Assert.Equal("D-000001", (await Documento(e, token, clave: "venta-4")).Propiedad("folio"));
        e.Reloj.Avanzar(TimeSpan.FromHours(2));
        // Vencida: la clave ya no protege y la operación se ejecuta como nueva. (La sesión sigue vigente: 600 minutos de acceso.)
        var token2 = await e.TokenDeAsync("capturista");
        Assert.Equal("D-000002", (await Documento(e, token2, clave: "venta-4")).Propiedad("folio"));

        var larga = await Documento(e, token2, clave: new string('x', 65));
        Assert.Equal(HttpStatusCode.BadRequest, larga.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, (await Documento(e, token2, clave: " ")).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_las_series_se_administran_sin_retroceder_y_no_se_repiten_por_sucursal_y_tipo()
    {
        var (e, admin) = await EscenarioConSerieAsync();
        using var _e = e;

        var lista = await e.ObtenerAsync("/api/v1/core/series?tipoDocumento=" + ModuloTransversalesPrueba.TipoDeFolio, admin);
        var serie = Assert.Single(lista.Cuerpo.GetProperty("datos").EnumerateArray());
        var id = serie.GetProperty("id").GetString();
        Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), serie.GetProperty("sucursalId").GetString());
        Assert.Equal("D-", serie.GetProperty("prefijo").GetString());
        Assert.Equal(1, serie.GetProperty("siguiente").GetInt64());
        Assert.Equal(6, serie.GetProperty("longitud").GetInt32());
        Assert.True(serie.GetProperty("activa").GetBoolean());

        var repetida = await e.PublicarAsync("/api/v1/core/series", admin, new { tipoDocumento = ModuloTransversalesPrueba.TipoDeFolio, prefijo = "X", siguiente = 1, longitud = 4 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetida.Estado);
        Assert.Equal("core.serie.repetida", repetida.Codigo);

        var adelanta = await e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { siguiente = 100, version = 1 });
        Assert.Equal(HttpStatusCode.OK, adelanta.Estado);
        Assert.Equal(100, adelanta.Cuerpo.GetProperty("siguiente").GetInt64());
        Assert.Equal(2, adelanta.Cuerpo.GetProperty("version").GetInt32());

        var retrocede = await e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { siguiente = 50, version = 2 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, retrocede.Estado);
        Assert.Equal("core.serie.retroceso_no_permitido", retrocede.Codigo);
        var igual = await e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { siguiente = 100, version = 2 });
        Assert.Equal("core.serie.retroceso_no_permitido", igual.Codigo);

        var vieja = await e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { prefijo = "Z-", version = 1 });
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/core/series/{Guid.NewGuid()}", admin, new { prefijo = "Z-", version = 1 })).Estado);

        // Una serie desactivada no asigna folios.
        _ = await e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { activa = false, version = 2 });
        var (_, token) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));
        var sin = await Documento(e, token);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sin.Estado);
        Assert.Equal("core.serie.no_disponible", sin.Codigo ?? sin.Texto.Split('"')[3]);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_la_purga_borra_lo_enviado_de_mas_de_90_dias_conserva_lo_no_enviado_por_viejo_que_sea_y_la_secuencia_no_se_reinicia()
    {
        var (e, _) = await EscenarioConSerieAsync();
        using var _e = e;
        var (_, token) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));
        // Los inicios de sesión ya publicaron (IT-690): quedan pendientes con las secuencias hasta «b» y la purga no los toca.
        var b = await UltimaSecuenciaAsync(e);
        _ = await Documento(e, token);
        _ = await Documento(e, token);
        _ = await Documento(e, token);

        // DEC-139 (sustituye a DEC-096): el b+1 ya se envió y es viejo, se purga; el b+2 es todavía más viejo pero no se ha enviado, se conserva; el b+3 es reciente.
        await e.EjecutarAsync($"UPDATE syn_bandeja_salida SET estado = 'enviado', enviado_en = UTC_TIMESTAMP(3) - INTERVAL 91 DAY, ocurrio_en = UTC_TIMESTAMP(3) - INTERVAL 91 DAY WHERE secuencia = {b + 1}");
        await e.EjecutarAsync($"UPDATE syn_bandeja_salida SET ocurrio_en = UTC_TIMESTAMP(3) - INTERVAL 500 DAY WHERE secuencia = {b + 2}");

        // IT-411/IT-420: solo se purga lo que el central ya confirmó (secuencia <= purgable_hasta). Se confirma hasta la b+1: el b+2 sigue sin borrarse por viejo que sea.
        await e.EjecutarAsync(
            "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, estado, purgable_hasta, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), 'https://central.prueba.invalid', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'adoptar', UNHEX(SHA2('prueba', 256)), 1, 'enlazado', {b + 1}, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");

        // El reloj de la prueba está en 2026-11-30; los eventos se escribieron con la hora real: se purga lo anterior a 90 días del reloj.
        e.Reloj.Ahora = DateTimeOffset.UtcNow;
        var borrados = await e.EnOperacionAsync(s => s.GetRequiredService<PurgarBandejaDeSalida>().EjecutarAsync(CancellationToken.None));

        Assert.Equal(1, borrados);
        Assert.Equal([b + 2, b + 3], await LeerSecuenciasAsync(e, $"SELECT secuencia FROM syn_bandeja_salida WHERE {SinEventosDeSesion} ORDER BY secuencia"));
        Assert.Equal(b, await e.ContarAsync("syn_bandeja_salida", $"secuencia <= {b} AND estado = 'pendiente'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", $"secuencia = {b + 2} AND estado = 'pendiente'"));
        var otroToken = await e.TokenDeAsync("capturista");
        var c = await UltimaSecuenciaAsync(e);
        _ = await Documento(e, otroToken);

        // La secuencia no se reinicia ni rellena la purgada: el documento nuevo va después de todo lo anterior.
        Assert.True(c >= b + 3);
        Assert.Equal([b + 2, b + 3, c + 1], await LeerSecuenciasAsync(e, $"SELECT secuencia FROM syn_bandeja_salida WHERE {SinEventosDeSesion} ORDER BY secuencia"));
    }

    [Fact]
    public void AC_IT021_3_el_resultado_de_un_folio_lleva_el_prefijo_el_numero_y_el_texto()
    {
        var folio = new FolioAsignado("D-", 7, "D-000007");

        Assert.Equal("D-", folio.Prefijo);
        Assert.Equal(7, folio.Numero);
        Assert.Equal("D-000007", folio.Texto);
        Assert.True(Resultado.Correcto(folio).EsCorrecto);
    }
}
