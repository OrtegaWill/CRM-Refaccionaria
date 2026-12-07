using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// Cancelación y sustitución (SPEC-FIS-001 §6.1 punto 13; CP-FIS-72, 73 y 74; FR-FIS-007). Contra el simulador. Los nombres del contrato (rutas, campos, códigos y estados) se escriben
/// aquí con literales propios (L4).
/// </summary>
public sealed class CancelacionYSustitucionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mundo(MundoDeTimbrado M, MundoDeCorrecciones C, string Cancela, string Limitado, string Autoriza) : IDisposable
    {
        public EscenarioDeSesion E => M.E;

        public void Dispose() => M.Dispose();
    }

    private async Task<Mundo> MundoAsync()
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero", [.. EscenarioVentas.Todos, "ven.venta.cancelar", "ven.devolucion.registrar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente", ["ven.cancelacion.autorizar", "ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo"]);
        var adminFin = await e.UsuarioFinAsync("adminfin");
        await e.SerieAsync(m.T.Admin, "ven.devolucion");
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.egreso", prefijo = "S1H-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        var devolver = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{devolver}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DEVOL', 'Motivo DEVOL', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        var cancelarVenta = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{cancelarVenta}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'CANCV', 'Motivo CANCV', 'cancelacionVenta', 1, UTC_TIMESTAMP(3))");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_tipo_relacion", "empresa", "01");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_uso_cfdi", "empresa", "G03");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_forma_pago", "empresa", "factura");
        var cancela = await EscenarioFiscal.UsuarioAsync(e, "cancela", "fis.factura.cancelar", "fis.comprobante.consultar");
        var limitado = await e.UsuarioConLimitesAsync("limitado", ["fis.factura.cancelar", "fis.comprobante.consultar"], new Dictionary<string, decimal> { ["fis.factura.cancelar"] = 0m });
        var autoriza = await EscenarioFiscal.UsuarioAsync(e, "autoriza", "fis.factura.cancelar", "fis.comprobante.consultar");
        return new Mundo(m, new MundoDeCorrecciones(e, m.T, cajero, gerente, adminFin, cancelarVenta, devolver), cancela, limitado, autoriza);
    }

    private static async Task<(string Documento, Guid Factura)> TimbradaAsync(Mundo w)
    {
        var documento = await w.M.VentaCobradaAsync();
        var id = Guid.CreateVersion7();
        var r = await w.M.FacturarAsync(documento, id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(id));
        return (documento, id);
    }

    private static Task<int> VersionAsync(Mundo w, Guid comprobante) =>
        w.E.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{comprobante}')");

    private static async Task<RespuestaHttp> CancelarAsync(
        Mundo w, Guid comprobante, string motivo = "02", Guid? cancelacionId = null, string? token = null, int? version = null, string? autorizacion = null) =>
        await w.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{comprobante}/cancelar", token ?? w.Cancela,
            new { cancelacionId = cancelacionId ?? Guid.CreateVersion7(), motivo, observaciones = "Cancelada en la prueba", autorizacionId = autorizacion, version = version ?? await VersionAsync(w, comprobante) },
            Guid.NewGuid().ToString());

    private static async Task<RespuestaHttp> SustituirAsync(Mundo w, Guid comprobante, Guid sustituto, string? token = null, int? version = null, string? autorizacion = null) =>
        await w.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{comprobante}/sustituir", token ?? w.Cancela,
            new { comprobanteId = sustituto, usoCfdi = "G03", formaPago = "01", observaciones = "Corregida en la prueba", autorizacionId = autorizacion, version = version ?? await VersionAsync(w, comprobante) },
            Guid.NewGuid().ToString());

    /// <summary>Lo que el reloj haría: las esperas de la cola de cancelar ya vencieron.</summary>
    private static Task AdelantarAsync(Mundo w) =>
        w.E.EjecutarAsync("UPDATE fis_cola SET proximo_en = '2000-01-01' WHERE operacion = 'cancelar' AND estado = 'pendiente'");

    private static Task<long> CancelacionesEnColaAsync(Mundo w, Guid comprobante) =>
        w.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM fis_cola WHERE operacion = 'cancelar' AND comprobante_id = UUID_TO_BIN('{comprobante}')");

    private static Task<string> DocumentoAsync(Mundo w, Guid comprobante) =>
        w.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(papel, '|', activo) FROM fis_comprobante_documento WHERE comprobante_id = UUID_TO_BIN('{comprobante}')");

    /// <summary>Pide cancelar la venta en VEN; la restricción de FIS se evalúa antes del reembolso y de la autorización.</summary>
    private static async Task<RespuestaHttp> CancelarVentaAsync(Mundo w, string documento) =>
        await w.C.CancelarAsync(documento, await w.C.VersionAsync(documento));

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_73_cancelar_con_motivo_02_queda_en_proceso_y_vigente_hasta_el_acuse_y_la_misma_solicitud_no_cancela_dos_veces()
    {
        using var w = await MundoAsync();
        var (_, factura) = await TimbradaAsync(w);
        var uuid = await w.M.UuidAsync(factura);
        var cancelacionId = Guid.CreateVersion7();

        var r = await CancelarAsync(w, factura, cancelacionId: cancelacionId);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("cancelacionEnProceso", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal("02", r.Cuerpo.GetProperty("cancelacion").GetProperty("motivo").GetString());
        Assert.Equal("ampara|1", await DocumentoAsync(w, factura));
        Assert.Equal(0, w.M.Simulador.VecesCancelado(uuid));
        Assert.Equal(1, await w.E.ContarAsync("syn_bandeja_salida", $"tipo = 'fis.comprobante.cancelacion_solicitada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.comprobanteId')) = '{factura}'"));
        Assert.Equal(1, await w.E.ContarAsync("core_bitacora", $"entidad = 'fis_comprobante' AND entidad_id = UUID_TO_BIN('{factura}') AND accion = 'cancelar'"));

        // La misma solicitud otra vez (otra clave de idempotencia): lo que quedó, sin otra entrada.
        var otraVez = await CancelarAsync(w, factura, cancelacionId: cancelacionId, version: 1);
        Assert.True(otraVez.Estado == HttpStatusCode.OK, otraVez.Texto);
        Assert.Equal(1, await CancelacionesEnColaAsync(w, factura));

        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());

        Assert.Equal("cancelado", await w.M.EstadoAsync(factura));
        Assert.Equal("ampara|0", await DocumentoAsync(w, factura));
        Assert.Equal(1, w.M.Simulador.VecesCancelado(uuid));
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante_xml", $"comprobante_id = UUID_TO_BIN('{factura}') AND tipo = 'acuse'"));
        Assert.Equal(1, await w.E.ContarAsync("syn_bandeja_salida", $"tipo = 'fis.comprobante.cancelado' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.comprobanteId')) = '{factura}'"));
        Assert.Equal("terminada", await w.E.ConsultarEscalarAsync<string>($"SELECT estado FROM fis_cola WHERE operacion = 'cancelar' AND comprobante_id = UUID_TO_BIN('{factura}')"));

        // El identificador de cancelación no se repite en otro comprobante.
        var (_, otra) = await TimbradaAsync(w);
        var repetido = await CancelarAsync(w, otra, cancelacionId: cancelacionId);
        Assert.Equal(HttpStatusCode.Conflict, repetido.Estado);
        Assert.Equal("fis.comprobante.ya_registrado", repetido.Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_73_con_aceptacion_rechazo_y_silencio_y_respuesta_perdida_una_sola_solicitud_efectiva()
    {
        using var w = await MundoAsync();

        // Rechazo del receptor: vuelve a timbrado con el motivo visible y se puede pedir otra vez.
        var (_, factura) = await TimbradaAsync(w);
        var uuid = await w.M.UuidAsync(factura);
        w.M.Simulador.ProgramarCancelacion(uuid, GuionDeCancelacion.ConAceptacion);
        Assert.True((await CancelarAsync(w, factura)).Estado == HttpStatusCode.OK);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelacionEnProceso", await w.M.EstadoAsync(factura));
        Assert.Equal("enProceso", await w.E.ConsultarEscalarAsync<string>($"SELECT ultima_falla FROM fis_cola WHERE operacion = 'cancelar' AND comprobante_id = UUID_TO_BIN('{factura}')"));
        w.M.Simulador.ResolverAceptacion(uuid, acepta: false);
        await AdelantarAsync(w);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(factura));
        var detalle = await w.E.ObtenerAsync($"/api/v1/fis/comprobantes/{factura}", w.Cancela);
        Assert.False(string.IsNullOrEmpty(detalle.Cuerpo.GetProperty("cancelacion").GetProperty("rechazo").GetString()));
        Assert.Equal(1, await w.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.cancelacion_rechazada'"));
        Assert.Equal(0, w.M.Simulador.VecesCancelado(uuid));

        Assert.True((await CancelarAsync(w, factura)).Estado == HttpStatusCode.OK);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelado", await w.M.EstadoAsync(factura));
        Assert.Equal(1, w.M.Simulador.VecesCancelado(uuid));

        // Silencio: sigue en proceso, vigente, y no se vuelve a pedir.
        var (_, callada) = await TimbradaAsync(w);
        var uuidCallada = await w.M.UuidAsync(callada);
        w.M.Simulador.ProgramarCancelacion(uuidCallada, GuionDeCancelacion.Silencio);
        Assert.True((await CancelarAsync(w, callada)).Estado == HttpStatusCode.OK);
        for (var i = 0; i < 3; i++)
        {
            await AdelantarAsync(w);
            Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        }

        Assert.Equal("cancelacionEnProceso", await w.M.EstadoAsync(callada));
        Assert.Equal("ampara|1", await DocumentoAsync(w, callada));
        Assert.Equal(3, await w.E.ContarAsync("fis_bitacora", $"comprobante_id = UUID_TO_BIN('{callada}') AND operacion = 'cancelar' AND resultado = 'enProceso'"));
        Assert.Equal(0, w.M.Simulador.VecesCancelado(uuidCallada));

        // Respuesta perdida: el proveedor cancela y la respuesta no llega; la siguiente vuelta consulta antes de pedir y lo da por hecho.
        var (_, perdida) = await TimbradaAsync(w);
        var uuidPerdida = await w.M.UuidAsync(perdida);
        w.M.Simulador.ProgramarCancelacion(uuidPerdida, GuionDeCancelacion.RespuestaPerdida);
        Assert.True((await CancelarAsync(w, perdida)).Estado == HttpStatusCode.OK);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelacionEnProceso", await w.M.EstadoAsync(perdida));
        await AdelantarAsync(w);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelado", await w.M.EstadoAsync(perdida));
        Assert.Equal(1, w.M.Simulador.VecesCancelado(uuidPerdida));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_113a_la_cola_consulta_antes_de_pedir_y_la_clave_n_solo_sube_tras_un_rechazo_definitivo()
    {
        using var w = await MundoAsync();
        var (_, factura) = await TimbradaAsync(w);
        var uuid = await w.M.UuidAsync(factura);
        var referencia = "referencia:" + factura.ToString("N");

        // Rechazo del receptor: una solicitud; mientras está en proceso no se pide otra vez.
        w.M.Simulador.ProgramarCancelacion(uuid, GuionDeCancelacion.ConAceptacion);
        Assert.True((await CancelarAsync(w, factura)).Estado == HttpStatusCode.OK);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        await AdelantarAsync(w);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal([("referencia:" + factura.ToString("N") + "|1")], w.M.Espia.Cancelaciones.Select(s => "referencia:" + s.Referencia.Valor + "|" + s.NumeroDeSolicitud));
        w.M.Simulador.ResolverAceptacion(uuid, acepta: false);
        await AdelantarAsync(w);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(factura));
        Assert.Single(w.M.Espia.Cancelaciones);

        // La solicitud nueva tras el rechazo definitivo es la número 2.
        Assert.True((await CancelarAsync(w, factura)).Estado == HttpStatusCode.OK);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelado", await w.M.EstadoAsync(factura));
        Assert.Equal([referencia + "|1", referencia + "|2"], w.M.Espia.Cancelaciones.Select(s => "referencia:" + s.Referencia.Valor + "|" + s.NumeroDeSolicitud));

        // Respuesta perdida: la siguiente vuelta consulta, ve cancelado y no pide otra vez.
        var (_, perdida) = await TimbradaAsync(w);
        var uuidPerdida = await w.M.UuidAsync(perdida);
        w.M.Simulador.ProgramarCancelacion(uuidPerdida, GuionDeCancelacion.RespuestaPerdida);
        Assert.True((await CancelarAsync(w, perdida)).Estado == HttpStatusCode.OK);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        await AdelantarAsync(w);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelado", await w.M.EstadoAsync(perdida));
        Assert.Equal(1, w.M.Espia.Cancelaciones.Count(s => s.Uuid == uuidPerdida));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_129e_cancel_pending_sin_cambio_pide_atencion_a_las_horas_de_alerta_y_el_acuse_la_limpia()
    {
        using var w = await MundoAsync();
        var (_, factura) = await TimbradaAsync(w);
        var uuid = await w.M.UuidAsync(factura);
        w.M.Simulador.ProgramarCancelacion(uuid, GuionDeCancelacion.Silencio);
        Assert.True((await CancelarAsync(w, factura)).Estado == HttpStatusCode.OK);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal(0, await AtencionAsync(w, factura));

        // Con 13 horas sin cambio (la alerta de la cola es de 12 por omisión): atención, y sigue en proceso y consultándose.
        await w.E.EjecutarAsync($"UPDATE fis_comprobante SET cancelacion_solicitada_en = DATE_SUB(UTC_TIMESTAMP(3), INTERVAL 13 HOUR) WHERE id = UUID_TO_BIN('{factura}')");
        await AdelantarAsync(w);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal(1, await AtencionAsync(w, factura));
        Assert.Equal("cancelacionEnProceso", await w.M.EstadoAsync(factura));

        w.M.Simulador.ResolverAceptacion(uuid, acepta: true);
        await AdelantarAsync(w);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelado", await w.M.EstadoAsync(factura));
        Assert.Equal(0, await AtencionAsync(w, factura));
    }

    private static Task<long> AtencionAsync(Mundo w, Guid comprobante) =>
        w.E.ConsultarEscalarAsync<long>($"SELECT requiere_atencion FROM fis_comprobante WHERE id = UUID_TO_BIN('{comprobante}')");

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_002_cancelar_valida_motivo_estado_version_permiso_y_notas_de_credito_vivas()
    {
        using var w = await MundoAsync();
        var (documento, factura) = await TimbradaAsync(w);

        var cuatro = await CancelarAsync(w, factura, motivo: "04");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, cuatro.Estado);
        Assert.Equal("fis.cancelacion.motivo_no_valido", cuatro.Codigo);
        Assert.Equal("fis.cancelacion.motivo_no_valido", (await CancelarAsync(w, factura, motivo: "01")).Codigo);
        Assert.Equal(HttpStatusCode.Conflict, (await CancelarAsync(w, factura, version: 99)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await CancelarAsync(w, Guid.CreateVersion7(), version: 1)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await CancelarAsync(w, factura, token: w.M.F.Admin)).Estado);

        // Un comprobante que aún no se timbra no se cancela.
        var pendiente = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await w.M.FacturarAsync(await w.M.VentaCobradaAsync(), pendiente)).Estado);
        var noTimbrado = await CancelarAsync(w, pendiente);
        Assert.Equal(HttpStatusCode.Conflict, noTimbrado.Estado);
        Assert.Equal("fis.comprobante.transicion_no_valida", noTimbrado.Codigo);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());

        // Con una nota de crédito viva no se cancela ni se sustituye (punto 2, regla 5; F14).
        var linea = await w.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{documento}')");
        var devuelta = await w.C.DevolverAutorizadaAsync(documento, [EscenarioCorrecciones.Linea(linea, 1m)], devolucionId: EscenarioVentas.NuevoId());
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        Assert.Equal(1, (await w.E.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().EmitirPendientesAsync(false, CancellationToken.None))).Emitidas);
        var egreso = await w.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_comprobante WHERE tipo = 'egreso'");

        var conNota = await CancelarAsync(w, factura);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, conNota.Estado);
        Assert.Equal("fis.comprobante.con_relacionados", conNota.Codigo);
        Assert.Equal(egreso, conNota.Cuerpo.GetProperty("relacionados")[0].GetProperty("id").GetString());
        Assert.Equal("fis.comprobante.con_relacionados", (await SustituirAsync(w, factura, Guid.CreateVersion7())).Codigo);
        Assert.Equal("timbrado", await w.M.EstadoAsync(factura));
        Assert.Equal(0, await CancelacionesEnColaAsync(w, factura));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_004_cancelar_sobre_el_limite_del_rol_pide_autorizacion_y_con_ella_se_cancela()
    {
        using var w = await MundoAsync();
        var (_, factura) = await TimbradaAsync(w);

        var pedida = await CancelarAsync(w, factura, token: w.Limitado);

        Assert.Equal(HttpStatusCode.PreconditionRequired, pedida.Estado);
        Assert.Equal("fis.factura.cancelar", pedida.Propiedad("accion"));
        Assert.Equal("timbrado", await w.M.EstadoAsync(factura));
        var solicitud = pedida.Propiedad("solicitudId")!;
        var aprobada = await w.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", w.Autoriza, new { motivo = "Autorizada en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);

        var con = await CancelarAsync(w, factura, token: w.Limitado, autorizacion: solicitud);

        Assert.True(con.Estado == HttpStatusCode.OK, con.Texto);
        Assert.Equal("cancelacionEnProceso", await w.M.EstadoAsync(factura));

        // Sin límite en el rol no hay tope.
        var (_, otra) = await TimbradaAsync(w);
        Assert.Equal(HttpStatusCode.OK, (await CancelarAsync(w, otra)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_72_el_original_no_se_pide_cancelar_hasta_timbrar_el_sustituto_y_al_acuse_el_sustituto_ampara_la_venta()
    {
        using var w = await MundoAsync();
        var (documento, original) = await TimbradaAsync(w);
        var uuidOriginal = await w.M.UuidAsync(original);
        var sustituto = Guid.CreateVersion7();

        var r = await SustituirAsync(w, original, sustituto);

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("pendiente", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal("timbrado", await w.M.EstadoAsync(original));
        Assert.Equal(0, await CancelacionesEnColaAsync(w, original));
        Assert.Equal("sustituye|1", await DocumentoAsync(w, sustituto));
        Assert.Equal("ampara|1", await DocumentoAsync(w, original));
        Assert.Equal(
            $"{original}|{uuidOriginal}|04",
            await w.E.ConsultarEscalarAsync<string>(
                $"SELECT CONCAT(BIN_TO_UUID(relacionado_id), '|', uuid_relacionado, '|', tipo_relacion) FROM fis_comprobante_relacion WHERE comprobante_id = UUID_TO_BIN('{sustituto}')"));

        // Repetir con el mismo identificador devuelve el mismo; una segunda sustitución a la vez no.
        var repetida = await SustituirAsync(w, original, sustituto);
        Assert.True(repetida.Estado == HttpStatusCode.OK, repetida.Texto);
        Assert.True(repetida.Cuerpo.GetProperty("yaExistia").GetBoolean());
        Assert.Equal("fis.comprobante.sustitucion_en_curso", (await SustituirAsync(w, original, Guid.CreateVersion7())).Codigo);
        Assert.Equal("fis.comprobante.sustitucion_en_curso", (await CancelarAsync(w, original)).Codigo);

        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());

        Assert.Equal("timbrado", await w.M.EstadoAsync(sustituto));
        Assert.Equal("cancelado", await w.M.EstadoAsync(original));
        Assert.Equal("01", await w.E.ConsultarEscalarAsync<string>($"SELECT cancelacion_motivo FROM fis_comprobante WHERE id = UUID_TO_BIN('{original}')"));
        Assert.Equal(await w.M.UuidAsync(sustituto), await w.E.ConsultarEscalarAsync<string>($"SELECT CONVERT(cancelacion_sustituto_uuid USING utf8mb4) FROM fis_comprobante WHERE id = UUID_TO_BIN('{original}')"));
        Assert.Equal("ampara|0", await DocumentoAsync(w, original));
        Assert.Equal("ampara|1", await DocumentoAsync(w, sustituto));
        var xml = Encoding.UTF8.GetString(await w.E.ConsultarEscalarAsync<byte[]>($"SELECT contenido FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{sustituto}') AND tipo = 'timbrado'"));
        Assert.Contains("TipoRelacion=\"04\"", xml, StringComparison.Ordinal);
        Assert.Contains($"UUID=\"{uuidOriginal}\"", xml, StringComparison.OrdinalIgnoreCase);
        var estado = await w.E.ObtenerAsync($"/api/v1/fis/documentos/{documento}", w.Cancela);
        Assert.Equal(sustituto.ToString(), estado.Cuerpo.GetProperty("comprobanteId").GetString());
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_72_sustituto_rechazado_deja_el_original_y_cancelacion_rechazada_deja_dos_vigentes_con_atencion()
    {
        using var w = await MundoAsync();
        var (_, original) = await TimbradaAsync(w);
        var uuidOriginal = await w.M.UuidAsync(original);

        var rechazado = Guid.CreateVersion7();
        w.M.Simulador.Programar(MundoDeTimbrado.Referencia(rechazado), GuionDeTimbrado.Rechaza);
        Assert.Equal(HttpStatusCode.Created, (await SustituirAsync(w, original, rechazado)).Estado);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("rechazado", await w.M.EstadoAsync(rechazado));
        Assert.Equal("timbrado", await w.M.EstadoAsync(original));
        Assert.Equal("ampara|1", await DocumentoAsync(w, original));
        Assert.Equal(0, await CancelacionesEnColaAsync(w, original));

        var sustituto = Guid.CreateVersion7();
        w.M.Simulador.ProgramarCancelacion(uuidOriginal, GuionDeCancelacion.Rechaza);
        Assert.Equal(HttpStatusCode.Created, (await SustituirAsync(w, original, sustituto)).Estado);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(original));
        Assert.Equal("timbrado", await w.M.EstadoAsync(sustituto));
        Assert.Equal(2, await w.E.ContarAsync("fis_comprobante", $"requiere_atencion = 1 AND id IN (UUID_TO_BIN('{original}'), UUID_TO_BIN('{sustituto}'))"));

        // Volver a pedirla: la misma sustitución encola otra vez la cancelación del original.
        var otraVez = await SustituirAsync(w, original, Guid.CreateVersion7());
        Assert.True(otraVez.Estado == HttpStatusCode.OK, otraVez.Texto);
        Assert.Equal(sustituto.ToString(), otraVez.Cuerpo.GetProperty("comprobante").GetProperty("id").GetString());
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelado", await w.M.EstadoAsync(original));
        Assert.Equal("ampara|1", await DocumentoAsync(w, sustituto));
        Assert.Equal(0, await w.E.ContarAsync("fis_comprobante", $"requiere_atencion = 1 AND id = UUID_TO_BIN('{sustituto}')"));
        Assert.Equal(1, w.M.Simulador.VecesCancelado(uuidOriginal));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_72_el_sustituto_no_se_cancela_mientras_la_01_del_original_esta_en_proceso_y_si_cuando_no_procedio()
    {
        using var w = await MundoAsync();
        var (_, original) = await TimbradaAsync(w);
        var uuidOriginal = await w.M.UuidAsync(original);
        w.M.Simulador.ProgramarCancelacion(uuidOriginal, GuionDeCancelacion.ConAceptacion);
        var sustituto = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await SustituirAsync(w, original, sustituto)).Estado);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(sustituto));
        Assert.Equal("cancelacionEnProceso", await w.M.EstadoAsync(original));

        // La 01 del original espera al receptor: el sustituto no se cancela ni con 02 ni con 03.
        var con02 = await CancelarAsync(w, sustituto, motivo: "02");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, con02.Estado);
        Assert.Equal("fis.comprobante.sustitucion_en_curso", con02.Codigo);
        Assert.Equal("fis.comprobante.sustitucion_en_curso", (await CancelarAsync(w, sustituto, motivo: "03")).Codigo);
        Assert.Equal("timbrado", await w.M.EstadoAsync(sustituto));
        Assert.Equal(0, await CancelacionesEnColaAsync(w, sustituto));

        // El receptor rechaza la 01: dos vigentes; ahora sí se cancela el sustituto con 02 y se conserva el original (S9, pregunta 3).
        w.M.Simulador.ResolverAceptacion(uuidOriginal, acepta: false);
        await AdelantarAsync(w);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(original));
        var ahora = await CancelarAsync(w, sustituto, motivo: "02");
        Assert.True(ahora.Estado == HttpStatusCode.OK, ahora.Texto);

        // Con la 02 del sustituto en proceso, la 01 del original no se vuelve a pedir.
        Assert.Equal("fis.comprobante.sustitucion_en_curso", (await SustituirAsync(w, original, Guid.CreateVersion7())).Codigo);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelado", await w.M.EstadoAsync(sustituto));
        Assert.Equal("timbrado", await w.M.EstadoAsync(original));
        Assert.Equal("ampara|1", await DocumentoAsync(w, original));
        Assert.Equal("sustituye|0", await DocumentoAsync(w, sustituto));
        Assert.Equal(0, await w.E.ContarAsync("fis_comprobante_documento", "papel = 'sustituye' AND activo = 1"));

        // Tras el acuse de la 01, el sustituto ya ampara la venta y se cancela como cualquier factura.
        var (_, otro) = await TimbradaAsync(w);
        var otroSustituto = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await SustituirAsync(w, otro, otroSustituto)).Estado);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelado", await w.M.EstadoAsync(otro));
        Assert.Equal("ampara|1", await DocumentoAsync(w, otroSustituto));
        Assert.Equal(HttpStatusCode.OK, (await CancelarAsync(w, otroSustituto, motivo: "02")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_74_la_venta_amparada_no_se_cancela_ni_con_la_cancelacion_en_proceso_y_si_tras_el_acuse()
    {
        using var w = await MundoAsync();
        var (documento, factura) = await TimbradaAsync(w);

        var bloqueada = await CancelarVentaAsync(w, documento);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bloqueada.Estado);
        Assert.Equal("ven.documento.cancelacion_bloqueada", bloqueada.Codigo);
        Assert.Contains("La venta está en la factura S1F-", bloqueada.Texto, StringComparison.Ordinal);

        w.M.Simulador.ProgramarCancelacion(await w.M.UuidAsync(factura), GuionDeCancelacion.ConAceptacion);
        Assert.Equal(HttpStatusCode.OK, (await CancelarAsync(w, factura, motivo: "03")).Estado);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Contains("La venta está en la factura S1F-", (await CancelarVentaAsync(w, documento)).Texto, StringComparison.Ordinal);

        w.M.Simulador.ResolverAceptacion(await w.M.UuidAsync(factura), acepta: true);
        await AdelantarAsync(w);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelado", await w.M.EstadoAsync(factura));

        var libre = await CancelarVentaAsync(w, documento);
        Assert.NotEqual("ven.documento.cancelacion_bloqueada", libre.Codigo);
        Assert.DoesNotContain("La venta está en la factura", libre.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_73_ocho_cancelaciones_simultaneas_y_cinco_sustituciones_simultaneas_dan_una_sola()
    {
        using var w = await MundoAsync();
        var (_, factura) = await TimbradaAsync(w);
        var version = await VersionAsync(w, factura);

        var cancelaciones = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => CancelarAsync(w, factura, version: version)));

        Assert.Equal(1, cancelaciones.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.All(cancelaciones.Where(r => r.Estado != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.Estado));
        Assert.Equal(1, await CancelacionesEnColaAsync(w, factura));

        var (_, original) = await TimbradaAsync(w);
        var v = await VersionAsync(w, original);
        var sustituciones = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SustituirAsync(w, original, Guid.CreateVersion7(), version: v)));

        Assert.Equal(1, sustituciones.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante", $"sustituye_a_id = UUID_TO_BIN('{original}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task FIS_no_se_deshabilita_con_comprobantes_en_cola_o_con_la_cancelacion_en_proceso()
    {
        using var w = await MundoAsync();
        var (_, factura) = await TimbradaAsync(w);

        Assert.Empty(await w.E.EnOperacionAsync(s => s.GetServices<IProcesosAbiertos>().Single(p => p.Modulo == "fis").DescribirAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None)));
        w.M.Simulador.ProgramarCancelacion(await w.M.UuidAsync(factura), GuionDeCancelacion.Silencio);
        Assert.Equal(HttpStatusCode.OK, (await CancelarAsync(w, factura)).Estado);

        var abiertos = await w.E.EnOperacionAsync(s => s.GetServices<IProcesosAbiertos>().Single(p => p.Modulo == "fis").DescribirAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));
        Assert.Single(abiertos);
        Assert.Contains("cancelación en proceso", abiertos[0], StringComparison.Ordinal);
    }
}
