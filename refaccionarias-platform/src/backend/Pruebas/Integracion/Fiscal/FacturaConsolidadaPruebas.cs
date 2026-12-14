using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// Factura consolidada contra el simulador (IT-613; SPEC-VEN-004 §5 a §8, US-VEN-030b, FR-FIS-012, BR-FIS-002; AC-V2-11 a 13). Rutas, campos, códigos y estados escritos aquí (L4).
/// Todos los datos son inventados; nada se timbra de verdad.
/// </summary>
public sealed class FacturaConsolidadaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Consolidado = "/api/v1/fis/comprobantes/consolidado";
    private const string RfcDeOtro = "DDD010101DDA";

    private sealed record Mundo(MundoDeTimbrado M, MundoDeCorrecciones C, string Cancela) : IDisposable
    {
        public EscenarioDeSesion E => M.E;

        public void Dispose() => M.Dispose();
    }

    private async Task<Mundo> MundoAsync(Action<IServiceCollection>? mas = null)
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, mas);
        var e = m.E;
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero", [.. EscenarioVentas.Todos, "ven.devolucion.registrar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente", ["ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo"]);
        var adminFin = await e.UsuarioFinAsync("adminfin");
        await e.SerieAsync(m.T.Admin, "ven.devolucion");
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.egreso", prefijo = "S1H-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        var devolver = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{devolver}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DEVOL', 'Motivo DEVOL', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_tipo_relacion", "empresa", "01");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_uso_cfdi", "empresa", "G03");
        await e.ParametroAsync(m.T.Admin, "fis.egreso_forma_pago", "empresa", "factura");
        var cancela = await EscenarioFiscal.UsuarioAsync(e, "cancela", "fis.factura.cancelar", "fis.comprobante.consultar");
        return new Mundo(m, new MundoDeCorrecciones(e, m.T, cajero, gerente, adminFin, EscenarioVentas.NuevoId(), devolver), cancela);
    }

    /// <summary>Vende <paramref name="piezas"/> al cliente y las cobra completas.</summary>
    private static async Task<string> VentaAsync(Mundo w, string? cliente = null, decimal piezas = 1m)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await w.E.CalcularYVenderAsync(w.M.T.Admin, id, [new(w.M.Producto, piezas)], cliente ?? w.M.Cliente);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var total = await w.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{id}')");
        await w.C.CobrarAsync(id, total);
        return id;
    }

    private static async Task<string> OtroClienteAsync(Mundo w)
    {
        var id = await w.E.ClienteAsync(w.M.T, "Otro Cliente Ficticio");
        await w.E.EjecutarAsync(
            "INSERT INTO fis_receptor (id, empresa_id, tercero_id, rfc, nombre, regimen_fiscal, codigo_postal, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{id}'), '{RfcDeOtro}', 'OTRO RECEPTOR INVENTADO', '601', '06000', UTC_TIMESTAMP(3))");
        return id;
    }

    private static Task<RespuestaHttp> ConsolidarAsync(Mundo w, IEnumerable<string> documentos, Guid? comprobanteId = null, string? cliente = null, string? token = null, string? clave = null) =>
        w.E.ConClaveAsync(
            HttpMethod.Post, Consolidado, token ?? w.M.F.Admin,
            new { comprobanteId = comprobanteId ?? Guid.CreateVersion7(), clienteId = cliente ?? w.M.Cliente, documentoIds = documentos.ToArray(), usoCfdi = "G03", formaPago = "01" },
            clave ?? Guid.NewGuid().ToString());

    private static Task<long> FolioDeIngresoAsync(Mundo w) =>
        w.E.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'fis.ingreso'");

    private static Task<long> AmparadosAsync(Mundo w, Guid comprobante) =>
        w.E.ContarAsync("fis_comprobante_documento", $"comprobante_id = UUID_TO_BIN('{comprobante}') AND papel = 'ampara' AND activo = 1");

    private static Task<decimal> TotalAsync(Mundo w, string documento) =>
        w.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");

    private static async Task<Guid> ConsolidadoTimbradoAsync(Mundo w, IReadOnlyList<string> documentos)
    {
        var id = Guid.CreateVersion7();
        var r = await ConsolidarAsync(w, documentos, id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(id));
        return id;
    }

    private static async Task<string> DevolverUnaAsync(Mundo w, string documento)
    {
        var linea = await w.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{documento}')");
        var id = EscenarioVentas.NuevoId();
        var r = await w.C.DevolverAutorizadaAsync(documento, [EscenarioCorrecciones.Linea(linea, 1m)], devolucionId: id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    private static Task<VueltaDeNotasDeCredito> EmitirNotasAsync(Mundo w) =>
        w.E.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().EmitirPendientesAsync(false, CancellationToken.None));

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_11_el_consolidado_de_tres_documentos_es_un_comprobante_que_los_ampara_a_los_tres_y_se_timbra_y_repetirlo_no_crea_otro()
    {
        using var w = await MundoAsync();
        var e = w.E;
        var documentos = new[] { await VentaAsync(w), await VentaAsync(w, piezas: 2m), await VentaAsync(w) };
        var id = Guid.CreateVersion7();
        var clave = Guid.NewGuid().ToString();

        var r = await ConsolidarAsync(w, documentos, id, clave: clave);

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(id.ToString(), r.Cuerpo.GetProperty("id").GetString());
        Assert.Equal(1, await e.ContarAsync("fis_comprobante"));
        Assert.Equal(3, await AmparadosAsync(w, id));
        Assert.Equal(3, await e.ContarAsync("fis_comprobante_concepto", $"comprobante_id = UUID_TO_BIN('{id}')"));
        var suma = 0m;
        foreach (var d in documentos)
        {
            suma += await TotalAsync(w, d);
            Assert.Equal(1, await e.ContarAsync("fis_comprobante_concepto", $"comprobante_id = UUID_TO_BIN('{id}') AND documento_id = UUID_TO_BIN('{d}')"));
        }

        Assert.Equal(464.00m, suma);
        Assert.Equal(suma, await e.ConsultarEscalarAsync<decimal>($"SELECT total FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await e.ContarAsync("fis_cola", $"comprobante_id = UUID_TO_BIN('{id}') AND operacion = 'timbrar' AND estado = 'pendiente'"));
        Assert.Equal(1, await e.ContarAsync(
            "syn_bandeja_salida", $"tipo = 'fis.comprobante.registrado' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.comprobanteId')) = '{id}' AND JSON_LENGTH(cuerpo, '$.documentos') = 3"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'fis_comprobante' AND entidad_id = UUID_TO_BIN('{id}') AND accion = 'solicitarConsolidado'"));
        var folio = await FolioDeIngresoAsync(w);

        // Repetir (mutación 6): la misma clave, u otra clave con el mismo comprobante y los mismos documentos, devuelve lo que hay; con otros documentos, 409.
        var mismaClave = await ConsolidarAsync(w, documentos, id, clave: clave);
        Assert.True(mismaClave.Estado == HttpStatusCode.Created, mismaClave.Texto);
        var otraClave = await ConsolidarAsync(w, documentos.AsEnumerable().Reverse(), id);
        Assert.True(otraClave.Estado == HttpStatusCode.OK, otraClave.Texto);
        Assert.True(otraClave.Cuerpo.GetProperty("yaExistia").GetBoolean());
        var otrosDocumentos = await ConsolidarAsync(w, documentos.Take(2), id);
        Assert.True(otrosDocumentos.Estado == HttpStatusCode.Conflict, otrosDocumentos.Texto);
        Assert.Equal("fis.comprobante.ya_registrado", otrosDocumentos.Codigo);
        Assert.Equal(1, await e.ContarAsync("fis_comprobante"));
        Assert.Equal(folio, await FolioDeIngresoAsync(w));

        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(id));
        foreach (var d in documentos)
        {
            var estado = await e.ObtenerAsync($"/api/v1/fis/documentos/{d}", w.M.F.Admin);
            Assert.True(estado.Estado == HttpStatusCode.OK, estado.Texto);
            Assert.True(estado.Cuerpo.GetProperty("amparado").GetBoolean());
            Assert.Equal(id.ToString(), estado.Cuerpo.GetProperty("comprobanteId").GetString());
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_12_BR_FIS_002_un_documento_ya_facturado_no_entra_a_otro_consolidado_ni_a_la_vez_y_el_rechazo_no_gasta_folio()
    {
        using var w = await MundoAsync();
        var e = w.E;
        var a = await VentaAsync(w);
        var b = await VentaAsync(w);
        var c = await VentaAsync(w);
        var primero = Guid.CreateVersion7();
        var r = await ConsolidarAsync(w, [a, b], primero);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var folio = await FolioDeIngresoAsync(w);

        var otro = await ConsolidarAsync(w, [c, b]);
        Assert.True(otro.Estado == HttpStatusCode.Conflict, otro.Texto);
        Assert.Equal("BR-FIS-002", otro.Codigo);
        Assert.Contains("BR-FIS-002", otro.Texto, StringComparison.Ordinal);

        // Facturado por la individual: también.
        var individual = await w.M.FacturarAsync(c);
        Assert.True(individual.Estado == HttpStatusCode.Created, individual.Texto);
        var conIndividual = await ConsolidarAsync(w, [c]);
        Assert.True(conIndividual.Estado == HttpStatusCode.Conflict, conIndividual.Texto);
        Assert.Equal("BR-FIS-002", conIndividual.Codigo);
        Assert.Equal(2, await e.ContarAsync("fis_comprobante"));
        Assert.Equal(folio + 1, await FolioDeIngresoAsync(w));

        // A la vez (mutaciones 1 y 3): seis consolidados que comparten el documento y; uno gana, los demás 409 y solo se gasta un folio.
        var x = await VentaAsync(w);
        var y = await VentaAsync(w);
        var z = await VentaAsync(w);
        var antes = await FolioDeIngresoAsync(w);
        var juegos = new[] { new[] { x, y }, [y, z], [y], [x, y, z], [z, y], [y, x] };
        var respuestas = await Task.WhenAll(juegos.Select(j => ConsolidarAsync(w, j)));
        var ganador = respuestas.Single(s => s.Estado == HttpStatusCode.Created);
        Assert.All(respuestas.Where(s => s != ganador), s => Assert.True(s.Estado == HttpStatusCode.Conflict && s.Codigo == "BR-FIS-002", s.Texto));
        Assert.Equal(antes + 1, await FolioDeIngresoAsync(w));
        Assert.Equal(3, await e.ContarAsync("fis_comprobante"));
        foreach (var d in new[] { x, y, z })
        {
            Assert.True(await e.ContarAsync("fis_comprobante_documento", $"documento_venta_id = UUID_TO_BIN('{d}') AND activo = 1") <= 1);
        }

        // El mismo comprobante pedido a la vez con varias claves: uno lo crea, los demás reciben lo que hay; un solo folio.
        var p = await VentaAsync(w);
        var q = await VentaAsync(w);
        var mismo = Guid.CreateVersion7();
        antes = await FolioDeIngresoAsync(w);
        var repetidas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => ConsolidarAsync(w, [p, q], mismo)));
        Assert.Single(repetidas, s => s.Estado == HttpStatusCode.Created);
        Assert.All(repetidas, s => Assert.True(s.Estado is HttpStatusCode.Created or HttpStatusCode.OK, s.Texto));
        Assert.Equal(antes + 1, await FolioDeIngresoAsync(w));
        Assert.Equal(2, await AmparadosAsync(w, mismo));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_13_FR_FIS_012_documentos_de_otro_cliente_en_global_o_sin_datos_fiscales_se_rechazan_sin_crear_nada_ni_gastar_folio()
    {
        using var w = await MundoAsync(s => s.AddSingleton<IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var e = w.E;
        var deC = await VentaAsync(w);
        var otroCliente = await OtroClienteAsync(w);
        var deD = await VentaAsync(w, otroCliente);
        var folio = await FolioDeIngresoAsync(w);

        // Mutación 2.
        var mezcla = await ConsolidarAsync(w, [deC, deD]);
        Assert.True(mezcla.Estado == HttpStatusCode.UnprocessableEntity, mezcla.Texto);
        Assert.Equal("fis.documento.otro_cliente", mezcla.Codigo);
        var pedidoPorD = await ConsolidarAsync(w, [deD, deC], cliente: otroCliente);
        Assert.True(pedidoPorD.Estado == HttpStatusCode.UnprocessableEntity, pedidoPorD.Texto);
        Assert.Equal("fis.documento.otro_cliente", pedidoPorD.Codigo);

        // Sin datos fiscales: solo esta factura se rechaza (BR-FIS-001); la venta ya está hecha.
        var sinDatos = await e.ClienteAsync(w.M.T, "Cliente Sin Datos Ficticio");
        var deSinDatos = await VentaAsync(w, sinDatos);
        var rechazada = await ConsolidarAsync(w, [deSinDatos], cliente: sinDatos);
        Assert.True(rechazada.Estado == HttpStatusCode.UnprocessableEntity, rechazada.Texto);
        Assert.Equal("BR-FIS-001", rechazada.Codigo);

        // Inexistente, permiso y datos.
        var inexistente = await ConsolidarAsync(w, [deC, Guid.NewGuid().ToString()]);
        Assert.True(inexistente.Estado == HttpStatusCode.NotFound, inexistente.Texto);
        var sinPermiso = await EscenarioFiscal.UsuarioAsync(e, "sin-emitir", "fis.comprobante.consultar");
        var negado = await ConsolidarAsync(w, [deC], token: sinPermiso);
        Assert.True(negado.Estado == HttpStatusCode.Forbidden, negado.Texto);
        var repetido = await ConsolidarAsync(w, [deC, deC]);
        Assert.True(repetido.Estado == HttpStatusCode.UnprocessableEntity, repetido.Texto);
        Assert.Equal("core.datos_invalidos", repetido.Codigo);
        var vacio = await ConsolidarAsync(w, []);
        Assert.True(vacio.Estado == HttpStatusCode.UnprocessableEntity, vacio.Texto);

        // En una factura global.
        var serie = await e.PublicarAsync("/api/v1/core/series", w.M.T.Admin, new { tipoDocumento = "fis.global", prefijo = "S1G-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(w.M.T.Admin, "fis.global_periodicidad", "empresa", "diaria");
        var quien = await EscenarioFiscal.UsuarioAsync(e, "global-613", "fis.global.emitir", "fis.comprobante.consultar");
        e.Reloj.Avanzar(TimeSpan.FromDays(1));
        var global = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/fis/globales", quien,
            new { globalId = Guid.CreateVersion7(), desde = "2026-11-30", hasta = "2026-11-30", totalEsperado = 348.00m, documentosEsperados = 3 }, Guid.NewGuid().ToString());
        Assert.True(global.Estado == HttpStatusCode.Created, global.Texto);
        folio = await FolioDeIngresoAsync(w);
        var enGlobal = await ConsolidarAsync(w, [deC]);
        Assert.True(enGlobal.Estado == HttpStatusCode.UnprocessableEntity, enGlobal.Texto);
        Assert.Equal("fis.documento.en_factura_global", enGlobal.Codigo);

        Assert.Equal(1, await e.ContarAsync("fis_comprobante"));
        Assert.Equal(0, await e.ContarAsync("fis_comprobante", "tipo = 'ingreso'"));
        Assert.Equal(folio, await FolioDeIngresoAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task Cancelar_el_consolidado_libera_todos_sus_documentos_y_no_se_sustituye()
    {
        using var w = await MundoAsync();
        var e = w.E;
        var documentos = new[] { await VentaAsync(w), await VentaAsync(w), await VentaAsync(w) };
        var id = await ConsolidadoTimbradoAsync(w, documentos);
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");

        // D2: la sustitución lee un solo documento; el consolidado se cancela y se vuelve a facturar.
        var sustituir = await e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{id}/sustituir", w.Cancela,
            new { comprobanteId = Guid.CreateVersion7(), usoCfdi = "G03", formaPago = "01", observaciones = "Corregida en la prueba", version }, Guid.NewGuid().ToString());
        Assert.True(sustituir.Estado == HttpStatusCode.Conflict, sustituir.Texto);
        Assert.Equal("fis.comprobante.transicion_no_valida", sustituir.Codigo);
        Assert.Equal(1, await e.ContarAsync("fis_comprobante"));

        var cancelar = await e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{id}/cancelar", w.Cancela,
            new { cancelacionId = Guid.CreateVersion7(), motivo = "02", observaciones = "Cancelada en la prueba", version }, Guid.NewGuid().ToString());
        Assert.True(cancelar.Estado == HttpStatusCode.OK, cancelar.Texto);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("cancelado", await w.M.EstadoAsync(id));

        // Mutación 5: ningún documento queda amparado y los tres se vuelven a facturar juntos.
        Assert.Equal(0, await AmparadosAsync(w, id));
        var otraVez = await ConsolidarAsync(w, documentos);
        Assert.True(otraVez.Estado == HttpStatusCode.Created, otraVez.Texto);
    }

    private static async Task<List<string>> AccionesAsync(Mundo w, Guid comprobante)
    {
        var r = await w.E.ObtenerAsync($"/api/v1/fis/comprobantes/{comprobante}", w.Cancela);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("acciones").EnumerateArray().Select(a => a.GetString()!)];
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_624_el_consolidado_de_varias_ventas_no_anuncia_sustituir_pero_si_cancelar_y_la_factura_de_una_venta_lo_sigue_anunciando()
    {
        using var w = await MundoAsync();
        var e = w.E;

        // Mutaciones 1 y 5: dos ventas amparadas; se cancela y se vuelve a facturar, no se sustituye.
        var dos = await ConsolidadoTimbradoAsync(w, [await VentaAsync(w), await VentaAsync(w)]);
        var deDos = await AccionesAsync(w, dos);
        Assert.DoesNotContain("sustituir", deDos);
        Assert.Contains("cancelar", deDos);

        // D3: el consolidado de un solo documento se sustituye, como la factura de una venta.
        var uno = await ConsolidadoTimbradoAsync(w, [await VentaAsync(w)]);
        Assert.Equal(["sustituir", "cancelar"], await AccionesAsync(w, uno));

        // Mutación 2: la factura individual de una venta lo sigue anunciando.
        var venta = await VentaAsync(w);
        var individual = Guid.CreateVersion7();
        var r = await w.M.FacturarAsync(venta, individual);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(individual));
        Assert.Equal(["sustituir", "cancelar"], await AccionesAsync(w, individual));

        // Mutación 6: solo cuentan las filas «ampara» activas; una «corrige» y una «ampara» retirada de otras ventas no la vuelven consolidado.
        foreach (var (papel, activo) in new[] { ("corrige", 1), ("ampara", 0) })
        {
            var otra = await VentaAsync(w);
            await e.EjecutarAsync(
                "INSERT INTO fis_comprobante_documento (id, empresa_id, sucursal_id, comprobante_id, documento_venta_id, documento_folio, papel, total, activo, creado_en) " +
                $"SELECT UUID_TO_BIN('{Guid.CreateVersion7()}'), empresa_id, sucursal_id, comprobante_id, UUID_TO_BIN('{otra}'), 'V-FICTICIO-{papel}', '{papel}', 1.00, {activo}, UTC_TIMESTAMP(3) " +
                $"FROM fis_comprobante_documento WHERE comprobante_id = UUID_TO_BIN('{individual}') AND papel = 'ampara' AND activo = 1");
        }

        Assert.Equal(3, await e.ContarAsync("fis_comprobante_documento", $"comprobante_id = UUID_TO_BIN('{individual}')"));
        Assert.Equal(["sustituir", "cancelar"], await AccionesAsync(w, individual));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_003_la_devolucion_de_un_documento_del_consolidado_saca_su_nota_de_credito_y_la_anterior_a_facturar_tambien_F6()
    {
        using var w = await MundoAsync();
        var e = w.E;
        var conDevolucionPrevia = await VentaAsync(w, piezas: 3m);
        var previa = await DevolverUnaAsync(w, conDevolucionPrevia);
        var otro = await VentaAsync(w, piezas: 3m);
        var tercero = await VentaAsync(w);

        // Mutación 4: el consolidado lleva cada documento completo (F6); lo devuelto sale como egreso, no se resta dos veces.
        var id = await ConsolidadoTimbradoAsync(w, [conDevolucionPrevia, otro, tercero]);
        var suma = await TotalAsync(w, conDevolucionPrevia) + await TotalAsync(w, otro) + await TotalAsync(w, tercero);
        Assert.Equal(812.00m, suma);
        Assert.Equal(suma, await e.ConsultarEscalarAsync<decimal>($"SELECT total FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        var posterior = await DevolverUnaAsync(w, otro);

        var vuelta = await EmitirNotasAsync(w);

        Assert.Equal(2, vuelta.Emitidas);
        foreach (var (devolucion, documento) in new[] { (previa, conDevolucionPrevia), (posterior, otro) })
        {
            var importe = await e.ConsultarEscalarAsync<decimal>($"SELECT importe FROM ven_devolucion WHERE id = UUID_TO_BIN('{devolucion}')");
            Assert.Equal(116.00m, importe);
            var egreso = await e.ConsultarEscalarAsync<string>(
                $"SELECT BIN_TO_UUID(comprobante_id) FROM fis_comprobante_documento WHERE devolucion_id = UUID_TO_BIN('{devolucion}') AND papel = 'corrige' AND activo = 1");
            Assert.Equal(importe, await e.ConsultarEscalarAsync<decimal>($"SELECT total FROM fis_comprobante WHERE id = UUID_TO_BIN('{egreso}')"));
            Assert.Equal(documento, await e.ConsultarEscalarAsync<string>(
                $"SELECT BIN_TO_UUID(documento_venta_id) FROM fis_comprobante_documento WHERE devolucion_id = UUID_TO_BIN('{devolucion}')"));
            Assert.Equal(id.ToString(), await e.ConsultarEscalarAsync<string>(
                $"SELECT BIN_TO_UUID(relacionado_id) FROM fis_comprobante_relacion WHERE comprobante_id = UUID_TO_BIN('{egreso}')"));
        }

        Assert.Equal(3, await AmparadosAsync(w, id));
    }
}
