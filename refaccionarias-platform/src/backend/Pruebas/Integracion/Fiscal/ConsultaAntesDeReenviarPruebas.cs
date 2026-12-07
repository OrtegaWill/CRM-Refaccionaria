using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-002 (IT-415, FX2) contra el simulador del puerto: id del proveedor (T-H5), clave de idempotencia (§6.2), consulta antes de reenviar (§6.2.1), <c>Retry-After</c> (§6.3) y D-07
/// (§6.8). Cada caso cuenta los <c>POST</c> y los timbres del simulador. Estados, claves, plazos y motivos escritos aquí (L4).
/// </summary>
public sealed class ConsultaAntesDeReenviarPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<MundoDeTimbrado> MundoAsync() => MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static string Donde(Guid id) => $"comprobante_id = UUID_TO_BIN('{id}')";

    private static Task<string> CampoAsync(MundoDeTimbrado m, Guid id, string campo) =>
        m.E.ConsultarEscalarAsync<string>($"SELECT COALESCE(CAST({campo} AS CHAR), '') FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");

    private static Task<string> PrimerEnvioAsync(MundoDeTimbrado m, Guid id) =>
        m.E.ConsultarEscalarAsync<string>($"SELECT COALESCE(CAST(clave_primer_envio_en AS CHAR), '') FROM fis_cola WHERE {Donde(id)} AND operacion = 'timbrar'");

    private static string Clave(Guid id, int armado) => $"{id:N}-{armado}";

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_117_un_202_guarda_el_id_y_despues_solo_se_consulta_con_espera_hasta_un_timbre()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        var r = MundoDeTimbrado.Referencia(id);
        m.Simulador.IdDelProveedor = true;
        m.Simulador.ConsultaPorReferencia = false;
        m.Simulador.Programar(r, GuionDeTimbrado.Timbrando);

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal("sim_000001", await CampoAsync(m, id, "proveedor_documento_id"));
        Assert.Equal("pendiente", await m.ColaAsync(id));
        Assert.Equal(1, m.Simulador.Posts(r));

        // Espera creciente: sin avanzar el reloj no se vuelve a consultar.
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal(0, m.Simulador.Consultas(r));

        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal(1, m.Simulador.Consultas(r));
        Assert.Equal("sim_000001", m.Simulador.Solicitudes(r)[^1].ProveedorDocumentoId);

        m.Simulador.TerminarTimbrado(r);
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(1, m.Simulador.Posts(r));
        Assert.Equal(1, m.Simulador.VecesTimbrado(r));
        Assert.All(m.Simulador.Solicitudes(r), s => Assert.Equal(Clave(id, 1), s.ClaveDeIdempotencia));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_122_y_105_needsReconciliation_con_id_no_hace_post_ni_pide_atencion_a_las_80_horas_y_al_conciliar_hay_un_timbre()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        var r = MundoDeTimbrado.Referencia(id);
        m.Simulador.IdDelProveedor = true;
        m.Simulador.ConsultaPorReferencia = false;
        m.Simulador.Programar(r, GuionDeTimbrado.NecesitaConciliacion);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        m.E.Reloj.Avanzar(TimeSpan.FromHours(80));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("0", await CampoAsync(m, id, "requiere_atencion"));
        Assert.Equal("1", await CampoAsync(m, id, "armado_numero"));
        Assert.Equal(1, m.Simulador.Posts(r));
        Assert.Equal(1, m.Simulador.Consultas(r));

        m.Simulador.Conciliar(r);
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(1, m.Simulador.Posts(r));
        Assert.Equal(1, m.Simulador.VecesTimbrado(r));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_102_y_118_respuesta_perdida_se_reenvia_con_la_misma_clave_dentro_de_la_vigencia_y_hay_un_timbre()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        var r = MundoDeTimbrado.Referencia(id);
        m.Simulador.ConsultaPorReferencia = false;
        m.Simulador.VigenciaDeClave = TimeSpan.FromHours(72);
        m.Simulador.MargenDeClave = TimeSpan.FromMinutes(10);
        m.Simulador.Programar(r, GuionDeTimbrado.TimbraYCorta);
        var antes = m.E.Reloj.Ahora;

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(1, m.Simulador.VecesTimbrado(r));
        var solicitudes = m.Simulador.Solicitudes(r);
        Assert.Equal(2, solicitudes.Count);
        Assert.Equal([Clave(id, 1), Clave(id, 1)], solicitudes.Select(s => s.ClaveDeIdempotencia));
        Assert.Null(solicitudes[0].ClavePrimerEnvioEn);
        Assert.True(Math.Abs((solicitudes[1].ClavePrimerEnvioEn!.Value - antes).TotalMilliseconds) < 1);
        Assert.Equal(solicitudes[0].Sha256.ToArray(), solicitudes[1].Sha256.ToArray());
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_123_clave_vencida_sin_id_no_hace_post_la_busqueda_lo_encuentra_y_hay_un_timbre()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        var r = MundoDeTimbrado.Referencia(id);
        m.Simulador.ConsultaPorReferencia = false;
        m.Simulador.VigenciaDeClave = TimeSpan.FromHours(1);
        m.Simulador.Programar(r, GuionDeTimbrado.ErrorInternoQueTimbra);
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        Assert.Equal("porConfirmar", await m.EstadoAsync(id));

        m.E.Reloj.Avanzar(TimeSpan.FromHours(2));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(1, m.Simulador.Posts(r));
        Assert.Equal(2, m.Simulador.Consultas(r)); // la búsqueda y la consulta del recurso encontrado
        Assert.Equal(1, m.Simulador.VecesTimbrado(r));
        Assert.Equal("sim_000001", await CampoAsync(m, id, "proveedor_documento_id"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_124_clave_vencida_sin_coincidencia_pide_atencion_y_una_busqueda_cortada_no_cuenta_como_ninguna()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        var r = MundoDeTimbrado.Referencia(id);
        m.Simulador.ConsultaPorReferencia = false;
        m.Simulador.VigenciaDeClave = TimeSpan.FromHours(1);
        m.Simulador.Programar(r, GuionDeTimbrado.ErrorInterno);
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());

        // Cortada a media paginación: no se sabe, sin atención, y se repite después.
        m.Simulador.BusquedaIncompleta = true;
        m.E.Reloj.Avanzar(TimeSpan.FromHours(2));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal("0", await CampoAsync(m, id, "requiere_atencion"));
        Assert.Equal(1, m.Simulador.Consultas(r));

        m.Simulador.BusquedaIncompleta = false;
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal("1", await CampoAsync(m, id, "requiere_atencion"));
        Assert.Equal("La clave del proveedor venció sin confirmar el timbrado: confirme en el portal del proveedor o del SAT.", await CampoAsync(m, id, "atencion_motivo"));
        Assert.Equal("1", await CampoAsync(m, id, "armado_numero"));
        Assert.Equal(1, m.Simulador.Posts(r));
        Assert.Equal(0, m.Simulador.VecesTimbrado(r));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_documento", $"{Donde(id)} AND activo = 1"));

        // Con atención no se toca solo.
        m.E.Reloj.Avanzar(TimeSpan.FromHours(80));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal(1, m.Simulador.Posts(r));
        Assert.Equal(2, m.Simulador.Consultas(r));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_119_y_121_409_500_y_503_no_rearman_reenvian_la_misma_clave_con_espera_y_hay_un_timbre()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        var r = MundoDeTimbrado.Referencia(id);
        m.Simulador.ConsultaPorReferencia = false;
        m.Simulador.Programar(r, GuionDeTimbrado.EnProceso, GuionDeTimbrado.ErrorInterno, GuionDeTimbrado.ErrorInternoQueTimbra);

        // 409 y el primer reenvío (500) de inmediato; el siguiente espera.
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal(2, m.Simulador.Posts(r));

        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal(3, m.Simulador.Posts(r));

        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal("1", await CampoAsync(m, id, "armado_numero"));
        Assert.Equal(4, m.Simulador.Posts(r));
        Assert.Equal(1, m.Simulador.VecesTimbrado(r));
        Assert.All(m.Simulador.Solicitudes(r), s => Assert.Equal(Clave(id, 1), s.ClaveDeIdempotencia));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_120_reuso_de_clave_pide_atencion_sin_timbrar_ni_rearmar()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        var r = MundoDeTimbrado.Referencia(id);
        m.Simulador.ConsultaPorReferencia = false;
        m.Simulador.Programar(r, GuionDeTimbrado.ClaveReutilizada);

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        m.E.Reloj.Avanzar(TimeSpan.FromHours(80));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal("1", await CampoAsync(m, id, "requiere_atencion"));
        Assert.Equal("1", await CampoAsync(m, id, "armado_numero"));
        Assert.Equal(1, m.Simulador.Posts(r));
        Assert.Equal(0, m.Simulador.VecesTimbrado(r));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_116_un_429_no_se_reintenta_antes_del_retry_after_ni_lo_adelanta_otro_exito_y_solo_con_429_se_admite_rearmar()
    {
        using var m = await MundoAsync();
        var a = await m.ComprobanteAsync();
        var b = await m.ComprobanteAsync();
        var rb = MundoDeTimbrado.Referencia(b);

        // A murió entre enviar y anotar, ya timbrado por el proveedor; B recibe 429 con Retry-After de 10 minutos.
        await m.TimbrarPorFueraAsync(a);
        await m.E.EjecutarAsync($"UPDATE fis_cola SET estado = 'enviando', enviado_en = '{m.E.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}', intentos = 1 WHERE {Donde(a)}");
        m.Simulador.ReintentarDespues = TimeSpan.FromMinutes(10);
        m.Simulador.Programar(rb, GuionDeTimbrado.LimiteDePeticiones);
        Assert.Equal(VueltaDeCola.Detener, await m.ProcesarAsync());
        Assert.Equal(1, m.Simulador.Posts(rb));

        // A se recupera (petición lograda); B no se adelanta.
        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(61));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal("timbrado", await m.EstadoAsync(a));
        Assert.Equal(1, m.Simulador.Posts(rb));

        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(8));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal(1, m.Simulador.Posts(rb));

        // Todo lo de B fue 429: a las 71 horas consta que no se timbró y se vuelve a armar con clave nueva y sin primer envío.
        m.E.Reloj.Avanzar(TimeSpan.FromHours(71));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(b));
        Assert.Equal("2", await CampoAsync(m, b, "armado_numero"));
        var ultima = m.Simulador.Solicitudes(rb)[^1];
        Assert.Equal(Clave(b, 2), ultima.ClaveDeIdempotencia);
        Assert.Equal(2, ultima.ArmadoNumero);
        Assert.Null(ultima.ClavePrimerEnvioEn);
        Assert.Equal(1, m.Simulador.VecesTimbrado(rb));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_104_la_cola_manda_el_id_guardado_y_al_rearmar_lo_limpia_junto_con_el_primer_envio()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        var r = MundoDeTimbrado.Referencia(id);
        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET proveedor_documento_id = 'inv_previo' WHERE id = UUID_TO_BIN('{id}')");
        m.Simulador.RechazoDefinitivo = true;
        m.Simulador.Programar(r, GuionDeTimbrado.RechazaPorFecha);

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        var solicitudes = m.Simulador.Solicitudes(r);
        Assert.Equal("inv_previo", solicitudes[0].ProveedorDocumentoId);
        Assert.Null(solicitudes[1].ProveedorDocumentoId);
        Assert.Null(solicitudes[1].ClavePrimerEnvioEn);
        Assert.Equal([Clave(id, 1), Clave(id, 2)], solicitudes.Select(s => s.ClaveDeIdempotencia));
        Assert.Equal(string.Empty, await CampoAsync(m, id, "proveedor_documento_id"));
        Assert.NotEqual(string.Empty, await PrimerEnvioAsync(m, id));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_106_segundo_rechazo_por_fecha_con_un_envio_incierto_previo_pide_atencion_aunque_el_rechazo_sea_definitivo()
    {
        using var m = await MundoAsync();
        var documento = await m.VentaCobradaAsync();
        var id = Guid.CreateVersion7();
        Assert.Equal(System.Net.HttpStatusCode.Created, (await m.FacturarAsync(documento, id)).Estado);
        var r = MundoDeTimbrado.Referencia(id);
        m.Simulador.RechazoDefinitivo = true;
        m.Simulador.ConsultaPorReferencia = false;
        m.Simulador.Programar(r, GuionDeTimbrado.RechazaPorFecha, GuionDeTimbrado.ErrorInterno, GuionDeTimbrado.RechazaPorFecha);

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        await SigueAmparadoConAtencionAsync(m, id, documento, armado: 2, "Rechazo por fecha después de un envío incierto: confirme en el portal del proveedor o del SAT.");
        Assert.Equal(3, m.Simulador.Posts(r));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_106_segundo_rechazo_por_fecha_sin_rechazo_definitivo_pide_atencion_y_la_venta_sigue_amparada()
    {
        using var m = await MundoAsync();
        var documento = await m.VentaCobradaAsync();
        var id = Guid.CreateVersion7();
        Assert.Equal(System.Net.HttpStatusCode.Created, (await m.FacturarAsync(documento, id)).Estado);
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.RechazaPorFecha, GuionDeTimbrado.RechazaPorFecha);

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        await SigueAmparadoConAtencionAsync(
            m, id, documento, armado: 2, "Segundo rechazo por fecha y el proveedor no declara definitivos sus rechazos: confirme en el portal del proveedor o del SAT.");
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_106_un_rechazo_por_fecha_tras_un_envio_incierto_no_se_vuelve_a_fechar()
    {
        using var m = await MundoAsync();
        var documento = await m.VentaCobradaAsync();
        var id = Guid.CreateVersion7();
        Assert.Equal(System.Net.HttpStatusCode.Created, (await m.FacturarAsync(documento, id)).Estado);
        m.Simulador.RechazoDefinitivo = true;
        m.Simulador.ConsultaPorReferencia = false;
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.ErrorInterno, GuionDeTimbrado.RechazaPorFecha);

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        await SigueAmparadoConAtencionAsync(m, id, documento, armado: 1, "Rechazo por fecha después de un envío incierto: confirme en el portal del proveedor o del SAT.");
    }

    private static async Task SigueAmparadoConAtencionAsync(MundoDeTimbrado m, Guid id, string documento, int armado, string motivo)
    {
        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal("porConfirmar", await m.ColaAsync(id));
        Assert.Equal("1", await CampoAsync(m, id, "requiere_atencion"));
        Assert.Equal(motivo, await CampoAsync(m, id, "atencion_motivo"));
        Assert.Equal(armado.ToString(System.Globalization.CultureInfo.InvariantCulture), await CampoAsync(m, id, "armado_numero"));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_documento", $"{Donde(id)} AND activo = 1"));
        Assert.Equal(0, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.rechazado'"));
        Assert.True((await m.E.ObtenerAsync($"/api/v1/fis/documentos/{documento}", m.F.Admin)).Cuerpo.GetProperty("amparado").GetBoolean());

        // Con atención no se reintenta solo.
        var posts = m.Simulador.Posts(MundoDeTimbrado.Referencia(id));
        m.E.Reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal(posts, m.Simulador.Posts(MundoDeTimbrado.Referencia(id)));
    }
}
