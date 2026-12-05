using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// <c>POST /pos/reembolsos</c> (SPEC-POS-001 §5.1, SPEC-VEN-003 §5.1; IT-050 parte 2): pagos negativos, tope por pago, forma, orden de cobro, efectivo del turno, autorizaciones, todo o nada y carreras.
/// Datos ficticios; los códigos y las rutas van escritos aquí con literales propios (L4).
/// </summary>
public sealed class ReembolsosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/pos/reembolsos";

    private sealed record Mundo(MarcoDeCobro M, string Atiende, string Gerente, string Motivo, string Turno1, string Turno2);

    private async Task<Mundo> PrepararAsync(decimal fondoDeQuienAtiende = 100m, Fallas? fallas = null)
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas);
        var atiende = await m.E.ConPermisosAsync("atiende", [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(["ven.venta.cancelar", "ven.devolucion.registrar"]).Distinct()]);
        var gerente = await m.E.ConPermisosAsync("gerente", "ven.cancelacion.autorizar", "ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo");
        await m.E.SerieAsync(m.T.Admin, "ven.devolucion");
        var motivo = EscenarioVentas.NuevoId();
        await m.E.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'R1', 'Motivo R1', 'devolucionVenta', 1, UTC_TIMESTAMP(3)), "
            + $"(UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'R2', 'Motivo R2', 'cancelacionVenta', 1, UTC_TIMESTAMP(3))");
        var cancelar = await m.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_motivo WHERE clave = 'R2'");
        var t1 = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var t2 = await m.TurnoAbiertoAsync(atiende, m.Caja2, fondoDeQuienAtiende);
        return new Mundo(m, atiende, gerente, motivo + "|" + cancelar, t1, t2);
    }

    private static string MotivoDevolver(Mundo w) => w.Motivo.Split('|')[0];

    private static string MotivoCancelar(Mundo w) => w.Motivo.Split('|')[1];

    private static object R(string forma, decimal importe, string compensa, string? referencia = null, Guid? id = null) =>
        new { pagoId = id ?? Guid.CreateVersion7(), compensaAPagoId = compensa, formaPagoId = forma, importe, referencia };

    private static object Cancelacion(Mundo w, string doc, int version, object[] reembolsos, string? operacion = null, string[]? autorizaciones = null) =>
        new { tipo = "cancelacion", operacionId = operacion ?? EscenarioVentas.NuevoId(), documentoId = doc, motivoId = MotivoCancelar(w), observaciones = "Prueba", version, reembolsos, autorizacionIds = autorizaciones };

    private static object Devolucion(Mundo w, string doc, int version, decimal cantidad, object[] reembolsos, string? operacion = null, string[]? autorizaciones = null, string? linea = null) =>
        new
        {
            tipo = "devolucion",
            operacionId = operacion ?? EscenarioVentas.NuevoId(),
            documentoId = doc,
            motivoId = MotivoDevolver(w),
            observaciones = "Prueba",
            version,
            lineas = new[] { new { lineaId = linea ?? doc, cantidad, destino = "vendible" } },
            reembolsos,
            autorizacionIds = autorizaciones,
        };

    private static Task<RespuestaHttp> PostAsync(Mundo w, object cuerpo, string? clave = null, string? token = null) => w.M.E.ConClaveAsync(HttpMethod.Post, Ruta, token ?? w.Atiende, cuerpo, clave);

    /// <summary>Pide (428), el gerente aprueba y devuelve el identificador de la autorización, para reenviar la misma operación las veces que haga falta.</summary>
    private static async Task<string> AutorizarAsync(Mundo w, object cuerpoSinAutorizacion)
    {
        var pedida = await PostAsync(w, cuerpoSinAutorizacion);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        var aprobada = await w.M.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", w.Gerente, new { motivo = "Autorizado en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        return solicitud;
    }

    private static string PagoDe(RespuestaHttp venta, string forma) =>
        venta.Cuerpo.GetProperty("pagos").EnumerateArray().Single(p => p.GetProperty("formaPagoId").GetString() == forma).GetProperty("pagoId").GetString()!;

    private static async Task<(string Doc, RespuestaHttp Venta)> VenderAsync(Mundo w, decimal cantidad, params object[] pagos)
    {
        var doc = EscenarioVentas.NuevoId();
        var r = await w.M.VenderAsync(w.M.Cajero, doc, 100m * cantidad, pagos, cantidad: cantidad);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (doc, r);
    }

    private static string Num(decimal d) => d.ToString(CultureInfo.InvariantCulture);

    private static async Task<decimal> EfectivoEsperadoAsync(Mundo w, string turno) =>
        (await w.M.E.ObtenerAsync($"/api/v1/pos/turnos/{turno}", w.M.Supervisor)).Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo");

    private static Task<long> NegativosAsync(Mundo w, string? donde = null) => w.M.E.ContarAsync("pos_pago", "importe < 0" + (donde is null ? string.Empty : " AND " + donde));

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_los_pagos_reembolsables_dicen_lo_que_queda_por_pago_sin_revelar_el_efectivo_con_permiso_y_de_la_sucursal()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var (doc, venta) = await VenderAsync(w, 2m, MarcoDeCobro.Pago("efectivo", 120m), MarcoDeCobro.Pago("tarjeta", 80m, "APR-9"));
        var pEf = PagoDe(venta, "efectivo");
        var pTar = PagoDe(venta, "tarjeta");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var url = $"/api/v1/pos/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId={doc}";

        var antes = await w.M.E.ObtenerAsync(url, w.Atiende);
        Assert.True(antes.Estado == HttpStatusCode.OK, antes.Texto);
        var pagos = antes.Cuerpo.GetProperty("pagos").EnumerateArray().ToDictionary(p => p.GetProperty("pagoId").GetString()!);
        Assert.Equal(2, pagos.Count);
        Assert.Equal((120m, 0m, 120m, "efectivo", w.Turno1), (pagos[pEf].GetProperty("importe").GetDecimal(), pagos[pEf].GetProperty("reembolsado").GetDecimal(), pagos[pEf].GetProperty("reembolsable").GetDecimal(), pagos[pEf].GetProperty("formaPagoId").GetString(), pagos[pEf].GetProperty("turnoId").GetString()));
        Assert.Equal("APR-9", pagos[pTar].GetProperty("referencia").GetString());
        Assert.True(antes.Cuerpo.GetProperty("turnoActual").GetProperty("abierto").GetBoolean());
        Assert.False(antes.Cuerpo.GetProperty("turnoActual").GetProperty("deDiaAnterior").GetBoolean());
        Assert.DoesNotContain("esperado", antes.Texto, StringComparison.OrdinalIgnoreCase);

        // Una devolución parcial en efectivo: lo reembolsado y lo que queda se actualizan por pago.
        var autorizacion = await AutorizarAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)]));
        var devuelta = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)], autorizaciones: [autorizacion]));
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        var despues = (await w.M.E.ObtenerAsync(url, w.Atiende)).Cuerpo.GetProperty("pagos").EnumerateArray().Single(p => p.GetProperty("pagoId").GetString() == pEf);
        Assert.Equal((100m, 20m), (despues.GetProperty("reembolsado").GetDecimal(), despues.GetProperty("reembolsable").GetDecimal()));

        // Sin el permiso de cobrar, 403; un documento que no existe aquí, 404; un tipo que no es, 422.
        Assert.Equal(HttpStatusCode.Forbidden, (await w.M.E.ObtenerAsync(url, w.Gerente)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await w.M.E.ObtenerAsync($"/api/v1/pos/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId={EscenarioVentas.NuevoId()}", w.Atiende)).Estado);
        var tipo = await w.M.E.ObtenerAsync($"/api/v1/pos/reembolsos/pagos-reembolsables?documentoTipo=otro&documentoId={doc}", w.Atiende);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (tipo.Estado, tipo.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_una_cancelacion_reembolsa_cada_pago_en_su_forma_en_el_turno_de_quien_atiende_y_el_efectivo_esperado_cuadra_al_centavo()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 1m, MarcoDeCobro.Pago("efectivo", 60.50m), MarcoDeCobro.Pago("tarjeta", 39.50m, "APR-1"));
        var pEf = PagoDe(venta, "efectivo");
        var pTar = PagoDe(venta, "tarjeta");
        Assert.Equal(60.50m, await EfectivoEsperadoAsync(w, w.Turno1));
        Assert.Equal(100m, await EfectivoEsperadoAsync(w, w.Turno2));
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var sinAutorizar = Cancelacion(w, doc, version, [R("efectivo", 60.50m, pEf), R("tarjeta", 39.50m, pTar, "REF-77")]);
        var autorizacion = await AutorizarAsync(w, sinAutorizar);

        var r = await PostAsync(w, Cancelacion(w, doc, version, [R("efectivo", 60.50m, pEf), R("tarjeta", 39.50m, pTar, "REF-77")], autorizaciones: [autorizacion]));

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal((100m, w.Turno2, "cancelacion"), (r.Cuerpo.GetProperty("importeAReembolsar").GetDecimal(), r.Propiedad("turnoId"), r.Propiedad("tipo")));
        Assert.Equal(2, r.Cuerpo.GetProperty("reembolsos").GetArrayLength());
        Assert.Equal("cancelado", r.Cuerpo.GetProperty("resultado").GetProperty("estado").GetString());
        Assert.Equal(100m, r.Cuerpo.GetProperty("resultado").GetProperty("reembolsado").GetDecimal());
        Assert.Equal(2, await NegativosAsync(w, $"turno_id = UUID_TO_BIN('{w.Turno2}')"));
        Assert.Equal(1, await e.ContarAsync("pos_pago", $"importe = -60.50 AND forma_pago_id = 'efectivo' AND compensa_a_id = UUID_TO_BIN('{pEf}') AND cambio = 0 AND referencia IS NULL"));
        Assert.Equal(1, await e.ContarAsync("pos_pago", $"importe = -39.50 AND forma_pago_id = 'tarjeta' AND compensa_a_id = UUID_TO_BIN('{pTar}') AND referencia = 'REF-77'"));
        // Los pagos originales no cambian; el turno de la venta sigue como estaba y el de quien atiende baja exactamente lo devuelto.
        Assert.Equal(2, await e.ContarAsync("pos_pago", "importe > 0"));
        Assert.Equal(60.50m, await EfectivoEsperadoAsync(w, w.Turno1));
        Assert.Equal(39.50m, await EfectivoEsperadoAsync(w, w.Turno2));
        Assert.Equal(100m, await e.ConsultarEscalarAsync<decimal>($"SELECT importe_reembolsado FROM ven_cancelacion WHERE documento_id = UUID_TO_BIN('{doc}')"));
        Assert.Equal(50m, await e.ExistenciaAsync(w.M.Producto, w.M.T.Almacen));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.pago.devuelto'"));
        // Cuerpos de los eventos (SPEC-VEN-003 §5.1, eventos publicados): claves y valores de la especificación, con literales propios.
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.cancelado' AND " + string.Join(" AND ", new[] { "documentoId", "folio", "clienteId", "total", "estado", "motivoId", "cancelacionId", "importeReembolsado", "saldoFavorGenerado", "autorizacionId", "turnoId", "version", "creadoEn" }.Select(k => $"cuerpo LIKE '%\"{k}\"%'")) + " AND cuerpo LIKE '%\"cancelado\"%'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.pago.devuelto' AND " + string.Join(" AND ", new[] { "pagoId", "turnoId", "importe", "cambio", "compensaAId" }.Select(k => $"cuerpo LIKE '%\"{k}\"%'")) + " AND cuerpo LIKE '%-%'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.pagado' AND cuerpo LIKE '%\"reembolso\"%'"));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'pos_pago' AND accion = 'devolver'"));
        Assert.Equal(2, await e.ContarAsync("ven_documento_pago_aplicado", "tipo = 'reembolso'"));
        var reembolso = r.Cuerpo.GetProperty("reembolsos")[0].GetProperty("pagoId").GetString();
        var consulta = await e.ObtenerAsync($"/api/v1/pos/pagos/{reembolso}", w.Atiende);
        Assert.Equal((HttpStatusCode.OK, -60.50m), (consulta.Estado, consulta.Cuerpo.GetProperty("importe").GetDecimal()));
        var comprobante = await e.ObtenerAsync($"/api/v1/pos/comprobantes/{doc}", w.Atiende);
        Assert.Equal(2, comprobante.Cuerpo.GetProperty("reembolsos").GetArrayLength());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_corte_el_corte_del_turno_cuadra_al_centavo_despues_de_un_reembolso_en_efectivo()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 2m, MarcoDeCobro.Pago("efectivo", 200m));
        var pEf = PagoDe(venta, "efectivo");
        var cuerpo = Devolucion(w, doc, venta.Cuerpo.GetProperty("version").GetInt32(), 1m, [R("efectivo", 100m, pEf)]);
        var autorizacion = await AutorizarAsync(w, cuerpo);
        var r = await PostAsync(w, Devolucion(w, doc, venta.Cuerpo.GetProperty("version").GetInt32(), 1m, [R("efectivo", 100m, pEf)], autorizaciones: [autorizacion]));
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(0m, await EfectivoEsperadoAsync(w, w.Turno2));

        var version = (await e.ObtenerAsync($"/api/v1/pos/turnos/{w.Turno2}", w.Atiende)).Cuerpo.GetProperty("version").GetInt32();
        var corte = await e.CorteAsync(w.Atiende, w.Turno2, version, 0m);

        Assert.True(corte.Estado == HttpStatusCode.Created, corte.Texto);
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>("SELECT f.esperado FROM pos_corte_forma f JOIN pos_corte c ON c.id = f.corte_id WHERE c.turno_id = UUID_TO_BIN('" + w.Turno2 + "') AND c.tipo = 'corte' AND f.forma_pago_id = 'efectivo'"));
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>("SELECT f.diferencia FROM pos_corte_forma f JOIN pos_corte c ON c.id = f.corte_id WHERE c.turno_id = UUID_TO_BIN('" + w.Turno2 + "') AND c.tipo = 'corte' AND f.forma_pago_id = 'efectivo'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_una_devolucion_parcial_devuelve_en_el_orden_en_que_se_cobro_y_otro_orden_no_se_acepta()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        // Dos cobros distintos del mismo documento: primero 50 en efectivo y después 150 con tarjeta.
        var doc = await w.M.PendienteAsync(w.M.Cajero, 2m);
        var c1 = await w.M.CobrarAsync(w.M.Cajero, doc, [MarcoDeCobro.Pago("efectivo", 50m)]);
        // El reloj de la prueba es fijo: el primer cobro se manda una hora atrás para que haya un antes y un después.
        await w.M.E.EjecutarAsync("UPDATE pos_pago SET creado_en = DATE_SUB(creado_en, INTERVAL 1 HOUR)");
        var c2 = await w.M.CobrarAsync(w.M.Cajero, doc, [MarcoDeCobro.Pago("tarjeta", 150m, "APR-2")]);
        Assert.True(c1.Estado == HttpStatusCode.Created && c2.Estado == HttpStatusCode.Created, c2.Texto);
        var pEf = PagoDe(c1, "efectivo");
        var pTar = PagoDe(c2, "tarjeta");
        var version = (await w.M.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", w.Atiende)).Cuerpo.GetProperty("version").GetInt32();
        var linea = (await w.M.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", w.Atiende)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var autorizacion = await AutorizarAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 50m, pEf), R("tarjeta", 50m, pTar, "R-1")], linea: linea));

        var alReves = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("tarjeta", 100m, pTar, "R-1")], autorizaciones: [autorizacion], linea: linea));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.reembolso.orden_no_valido"), (alReves.Estado, alReves.Codigo));
        Assert.Equal(0, await NegativosAsync(w));
        Assert.Equal(0, await w.M.E.ContarAsync("ven_devolucion"));

        var bien = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 50m, pEf), R("tarjeta", 50m, pTar, "R-1")], autorizaciones: [autorizacion], linea: linea));
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
        Assert.Equal(2, await NegativosAsync(w));
        Assert.Equal(1, await w.M.E.ContarAsync("ven_devolucion", "importe_reembolsado = 100.00"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_nunca_se_reembolsa_mas_de_lo_pagado_por_ese_pago_ni_en_otra_forma_ni_sin_referencia_ni_mas_efectivo_del_que_hay()
    {
        var w = await PrepararAsync(fondoDeQuienAtiende: 0m);
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 1m, MarcoDeCobro.Pago("efectivo", 60.37m), MarcoDeCobro.Pago("tarjeta", 39.63m, "APR-3"));
        var pEf = PagoDe(venta, "efectivo");
        var pTar = PagoDe(venta, "tarjeta");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var autorizacion = await AutorizarAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 60.37m, pEf), R("tarjeta", 39.63m, pTar, "R-2")]));

        // Más de lo pagado por el pago: 70 contra los 60 que pagó en efectivo (la suma sí es la de la devolución).
        var mas = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 70m, pEf), R("tarjeta", 30m, pTar, "R-2")], autorizaciones: [autorizacion]));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.reembolso.excede_pagado"), (mas.Estado, mas.Codigo));
        Assert.Equal(60.37m, mas.Cuerpo.GetProperty("reembolsable").GetDecimal());
        Assert.Equal(pEf, mas.Propiedad("pagoId"));

        // Otra forma de pago que la del pago original.
        var forma = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("tarjeta", 60.37m, pEf, "R-2"), R("tarjeta", 39.63m, pTar, "R-2")], autorizaciones: [autorizacion]));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.reembolso.forma_no_permitida"), (forma.Estado, forma.Codigo));

        // Una tarjeta sin referencia, antes de tocar nada; y la suma distinta de la devolución.
        var sinReferencia = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 60.37m, pEf), R("tarjeta", 39.63m, pTar)], autorizaciones: [autorizacion]));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-POS-002"), (sinReferencia.Estado, sinReferencia.Codigo));
        var distinta = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 60.37m, pEf), R("tarjeta", 30m, pTar, "R-2")], autorizaciones: [autorizacion]));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.devolucion.reembolso_distinto"), (distinta.Estado, distinta.Codigo));
        Assert.Equal(100m, distinta.Cuerpo.GetProperty("aResolver").GetDecimal());

        // Un pago que no es de este documento.
        var (_, otraVenta) = await VenderAsync(w, 1m, MarcoDeCobro.Pago("efectivo", 100m));
        var ajeno = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 60.37m, PagoDe(otraVenta, "efectivo")), R("tarjeta", 39.63m, pTar, "R-2")], autorizaciones: [autorizacion]));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (ajeno.Estado, ajeno.Codigo));

        // Quien atiende no tiene efectivo (fondo 0): no se devuelve efectivo, y el monto no se revela.
        var sinEfectivo = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 60.37m, pEf), R("tarjeta", 39.63m, pTar, "R-2")], autorizaciones: [autorizacion]));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.reembolso.excede_efectivo"), (sinEfectivo.Estado, sinEfectivo.Codigo));
        Assert.DoesNotContain("60.37", sinEfectivo.Texto, StringComparison.Ordinal);
        Assert.Equal(0, await NegativosAsync(w));
        Assert.Equal(0, await e.ContarAsync("ven_devolucion"));
        Assert.Equal(48m, await e.ExistenciaAsync(w.M.Producto, w.M.T.Almacen));

        // El supervisor registra una entrada de caja y se reintenta con una clave nueva: pasa.
        var motivo = await e.MotivoAsync(w.M.Admin);
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(w.Atiende, w.Turno2, "entrada", 60.37m, motivo)).Estado);
        var bien = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 60.37m, pEf), R("tarjeta", 39.63m, pTar, "R-2")], autorizaciones: [autorizacion]), clave: "reintento-nueva");
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.devolucion.registrada' AND " + string.Join(" AND ", new[] { "devolucionId", "folio", "folioSerie", "folioNumero", "documentoId", "documentoFolio", "clienteId", "moneda", "preciosConImpuesto", "motivoId", "resolucion", "importeDevolucion", "aResolver", "importeReembolsado", "aCredito", "aSaldoFavor", "autorizacionId", "turnoId", "creadoEn", "lineas", "documento", "devolucionLineaId", "cantidadDevuelta", "movimientoId" }.Select(k => $"cuerpo LIKE '%\"{k}\"%'"))));
        Assert.Equal(0m, await EfectivoEsperadoAsync(w, w.Turno2));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_lo_ya_reembolsado_de_un_pago_se_descuenta_de_su_tope_en_la_devolucion_siguiente()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 2m, MarcoDeCobro.Pago("efectivo", 50.25m), MarcoDeCobro.Pago("tarjeta", 149.75m, "APR-9"));
        var pEf = PagoDe(venta, "efectivo");
        var pTar = PagoDe(venta, "tarjeta");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();

        // Primera devolución: una de las dos piezas (100), con 50.25 de efectivo y 49.75 de tarjeta.
        var op1 = EscenarioVentas.NuevoId();
        var a1 = await AutorizarAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 50.25m, pEf), R("tarjeta", 49.75m, pTar, "R-9")], op1));
        var primera = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 50.25m, pEf), R("tarjeta", 49.75m, pTar, "R-9")], op1, [a1]));
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);

        // Segunda: el efectivo del pago ya se devolvió por completo; pedir 50.25 otra vez excede lo reembolsable (0) de ese pago.
        var op2 = EscenarioVentas.NuevoId();
        var v2 = await e.ConsultarEscalarAsync<int>($"SELECT version FROM ven_documento WHERE id = UUID_TO_BIN('{doc}')");
        var a2 = await AutorizarAsync(w, Devolucion(w, doc, v2, 1m, [R("efectivo", 50.25m, pEf), R("tarjeta", 49.75m, pTar, "R-9")], op2));
        var segunda = await PostAsync(w, Devolucion(w, doc, v2, 1m, [R("efectivo", 50.25m, pEf), R("tarjeta", 49.75m, pTar, "R-9")], op2, [a2]));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.reembolso.excede_pagado"), (segunda.Estado, segunda.Codigo));
        Assert.Equal(0m, segunda.Cuerpo.GetProperty("reembolsable").GetDecimal());
        Assert.Equal(2, await NegativosAsync(w));
        Assert.Equal(1, await e.ContarAsync("ven_devolucion"));
    }

    private static async Task<string[]> DevolverUnaPiezaAsync(Mundo w, string doc, params object[] reembolsos)
    {
        var version = await w.M.E.ConsultarEscalarAsync<int>($"SELECT version FROM ven_documento WHERE id = UUID_TO_BIN('{doc}')");
        var operacion = EscenarioVentas.NuevoId();
        var autorizacion = await AutorizarAsync(w, Devolucion(w, doc, version, 1m, reembolsos, operacion));
        var r = await PostAsync(w, Devolucion(w, doc, version, 1m, reembolsos, operacion, [autorizacion]));
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return [.. r.Cuerpo.GetProperty("reembolsos").EnumerateArray().Select(x => x.GetProperty("pagoId").GetString()!)];
    }

    private static Task<RespuestaHttp> ComprobanteDeAsync(Mundo w, string doc, IEnumerable<string> pedidos, string copia = "false") =>
        w.M.E.ObtenerAsync($"/api/v1/pos/comprobantes/{doc}?copia={copia}" + string.Concat(pedidos.Select(p => "&reembolso=" + p)), w.Atiende);

    private static (decimal Importe, bool DeEsta)[] Marcas(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("reembolsos").EnumerateArray().Select(x => (x.GetProperty("importe").GetDecimal(), x.GetProperty("deEstaOperacion").GetBoolean()))];
    }

    private static void Rechazado(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal(("core.datos_invalidos", "reembolso"), (r.Codigo, r.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString()));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_POS_57_el_comprobante_marca_solo_los_reembolsos_de_la_operacion_pedida_y_conserva_la_lista()
    {
        var w = await PrepararAsync(500m);
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 2m, MarcoDeCobro.Pago("efectivo", 50.25m), MarcoDeCobro.Pago("tarjeta", 149.75m, "APR-9"));
        var pEf = PagoDe(venta, "efectivo");
        var pTar = PagoDe(venta, "tarjeta");
        var primera = await DevolverUnaPiezaAsync(w, doc, R("efectivo", 50.25m, pEf), R("tarjeta", 49.75m, pTar, "R-9"));
        e.Reloj.Avanzar(TimeSpan.FromSeconds(5));
        var segunda = await DevolverUnaPiezaAsync(w, doc, R("tarjeta", 100m, pTar, "R-10"));

        var deLaSegunda = Marcas(await ComprobanteDeAsync(w, doc, segunda));
        Assert.Equal([false, false, true], deLaSegunda.Select(x => x.DeEsta));
        Assert.Equal(-100m, deLaSegunda[2].Importe);
        var deLaPrimera = await ComprobanteDeAsync(w, doc, primera);
        Assert.Equal([true, true, false], Marcas(deLaPrimera).Select(x => x.DeEsta));
        Assert.All(deLaPrimera.Cuerpo.GetProperty("pagos").EnumerateArray(), p => Assert.False(p.TryGetProperty("deEstaOperacion", out _)));
        // Un solo renglón de la operación basta para pedirla: el otro queda como ajeno a lo pedido.
        Assert.Equal(1, Marcas(await ComprobanteDeAsync(w, doc, [primera[0]])).Count(x => x.DeEsta));

        var sin = await ComprobanteDeAsync(w, doc, []);
        Assert.Equal(3, sin.Cuerpo.GetProperty("reembolsos").GetArrayLength());
        Assert.DoesNotContain("deEstaOperacion", sin.Texto, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'pos_comprobante'"));

        // Rechazos, todos con copia=true: ninguno deja bitácora.
        var (otroDoc, otraVenta) = await VenderAsync(w, 2m, MarcoDeCobro.Pago("efectivo", 200m));
        e.Reloj.Avanzar(TimeSpan.FromSeconds(5));
        var delOtro = await DevolverUnaPiezaAsync(w, otroDoc, R("efectivo", 100m, PagoDe(otraVenta, "efectivo")));
        Rechazado(await ComprobanteDeAsync(w, doc, [pTar], "true"));
        Rechazado(await ComprobanteDeAsync(w, doc, delOtro, "true"));
        Rechazado(await ComprobanteDeAsync(w, doc, [Guid.CreateVersion7().ToString()], "true"));
        Rechazado(await ComprobanteDeAsync(w, doc, [primera[0], segunda[0]], "true"));
        Rechazado(await ComprobanteDeAsync(w, doc, [segunda[0], segunda[0]], "true"));
        foreach (var (empresa, sucursal) in new[] { (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId), (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId) })
        {
            var ajeno = EscenarioVentas.NuevoId();
            await CopiarPagoAsync(w, segunda[0], ajeno, $"UUID_TO_BIN('{empresa}')", $"UUID_TO_BIN('{sucursal}')", "turno_id");
            Rechazado(await ComprobanteDeAsync(w, doc, [ajeno], "true"));
        }

        var mal = await ComprobanteDeAsync(w, doc, [segunda[0], "no-es-uuid"], "true");
        Assert.Equal((HttpStatusCode.BadRequest, "core.peticion_mal_formada"), (mal.Estado, mal.Codigo));
        var inexistente = await ComprobanteDeAsync(w, EscenarioVentas.NuevoId(), [segunda[0], segunda[0]], "true");
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (inexistente.Estado, inexistente.Codigo));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'pos_comprobante'"));

        var copia = await ComprobanteDeAsync(w, doc, segunda, "true");
        Assert.Equal([false, false, true], Marcas(copia).Select(x => x.DeEsta));
        Assert.True(copia.Cuerpo.GetProperty("esCopia").GetBoolean());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'pos_comprobante'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_POS_57_se_admiten_veinte_reembolsos_de_una_operacion_y_no_se_mezclan_turnos()
    {
        var w = await PrepararAsync(500m);
        using var marco = w.M;
        var (doc, venta) = await VenderAsync(w, 2m, MarcoDeCobro.Pago("efectivo", 200m));
        var ids = (await DevolverUnaPiezaAsync(w, doc, R("efectivo", 100m, PagoDe(venta, "efectivo")))).ToList();
        for (var i = 0; i < 20; i++)
        {
            var nuevo = EscenarioVentas.NuevoId();
            await CopiarPagoAsync(w, ids[0], nuevo, "empresa_id", "sucursal_id", "turno_id");
            ids.Add(nuevo);
        }

        Assert.Equal(20, Marcas(await ComprobanteDeAsync(w, doc, ids.Take(20))).Count(x => x.DeEsta));
        Rechazado(await ComprobanteDeAsync(w, doc, ids));

        // Mismo momento pero otro turno: no es la misma operación.
        var deOtroTurno = EscenarioVentas.NuevoId();
        await CopiarPagoAsync(w, ids[0], deOtroTurno, "empresa_id", "sucursal_id", $"UUID_TO_BIN('{w.Turno1}')");
        Rechazado(await ComprobanteDeAsync(w, doc, [ids[0], deOtroTurno]));
    }

    /// <summary>Un renglón de reembolso igual a otro, con la empresa, la sucursal o el turno que se pidan: solo para armar casos de lectura.</summary>
    private static Task CopiarPagoAsync(Mundo w, string origen, string nuevo, string empresa, string sucursal, string turno) =>
        w.M.E.EjecutarAsync(
            "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, referencia, estado, pagado_tipo, pagado_id, compensa_a_id, creado_en, creado_por, dispositivo_id) "
            + $"SELECT UUID_TO_BIN('{nuevo}'), {empresa}, {sucursal}, {turno}, forma_pago_id, importe, cambio, referencia, estado, pagado_tipo, pagado_id, compensa_a_id, creado_en, creado_por, dispositivo_id FROM pos_pago WHERE id = UUID_TO_BIN('{origen}')");

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_una_venta_con_cambio_se_reembolsa_lo_que_quedo_en_caja_y_no_lo_entregado()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 1m, MarcoDeCobro.Pago("efectivo", 150m));
        var pEf = PagoDe(venta, "efectivo");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var autorizacion = await AutorizarAsync(w, Cancelacion(w, doc, version, [R("efectivo", 100m, pEf)]));

        // Lo entregado (150) no es lo que quedó en caja (100): el pago solo tiene 100 por devolver.
        var entregado = await PostAsync(w, Cancelacion(w, doc, version, [R("efectivo", 150m, pEf)], autorizaciones: [autorizacion]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, entregado.Estado);
        Assert.Equal("ven.cancelacion.reembolso_distinto", entregado.Codigo);
        Assert.Equal(100m, entregado.Cuerpo.GetProperty("importeAReembolsar").GetDecimal());
        Assert.Equal(0, await NegativosAsync(w));

        var bien = await PostAsync(w, Cancelacion(w, doc, version, [R("efectivo", 100m, pEf)], autorizaciones: [autorizacion]));
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
        Assert.Equal(1, await e.ContarAsync("pos_pago", "importe = -100.00 AND cambio = 0"));
        Assert.Equal(0m, await EfectivoEsperadoAsync(w, w.Turno2) - 0m);
        Assert.Equal(0m, await EfectivoEsperadoAsync(w, w.Turno1) - 100m);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_repetir_la_operacion_no_devuelve_el_dinero_dos_veces_con_la_misma_clave_ni_con_otra()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 2m, MarcoDeCobro.Pago("efectivo", 200m));
        var pEf = PagoDe(venta, "efectivo");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var operacion = EscenarioVentas.NuevoId();
        var pagoId = Guid.CreateVersion7();
        var autorizacion = await AutorizarAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf, id: pagoId)], operacion));
        object Cuerpo(Guid? pago = null) => Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf, id: pago ?? pagoId)], operacion, [autorizacion]);

        var primera = await PostAsync(w, Cuerpo(), clave: "misma-clave");
        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        var igual = await PostAsync(w, Cuerpo(), clave: "misma-clave");
        Assert.Equal((HttpStatusCode.Created, primera.Texto), (igual.Estado, igual.Texto));
        Assert.Equal(1, await NegativosAsync(w));

        // Otra clave y el mismo pagoId: el dinero ya salió.
        var mismoPago = await PostAsync(w, Cuerpo(), clave: "otra-clave");
        Assert.Equal((HttpStatusCode.Conflict, "pos.pago.ya_registrado"), (mismoPago.Estado, mismoPago.Codigo));
        // Otra clave, otro pagoId y la misma operación: la devolución ya está registrada.
        var otraOperacion = await PostAsync(w, Cuerpo(Guid.CreateVersion7()), clave: "tercera-clave");
        Assert.Equal((HttpStatusCode.Conflict, "ven.devolucion.ya_registrada"), (otraOperacion.Estado, otraOperacion.Codigo));
        Assert.Equal(1, await NegativosAsync(w));
        Assert.Equal(1, await e.ContarAsync("ven_devolucion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_si_falla_inventario_folio_evento_o_bitacora_no_queda_ni_devolucion_ni_pago_negativo_ni_salida_ni_folio()
    {
        var fallas = new Fallas();
        var w = await PrepararAsync(fallas: fallas);
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 1m, MarcoDeCobro.Pago("efectivo", 100m));
        var pEf = PagoDe(venta, "efectivo");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var autorizacion = await AutorizarAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)]));
        var existencia = await e.ExistenciaAsync(w.M.Producto, w.M.T.Almacen);
        var eventos = await e.ContarAsync("syn_bandeja_salida", "tipo IN ('pos.pago.devuelto', 'ven.devolucion.registrada')");
        var folio = await e.FolioSiguienteAsync();

        var disparadores = new Dictionary<string, (string Tabla, string Cuando)>
        {
            ["inv"] = ("inv_movimiento", "1 = 1"),
            ["pos"] = ("pos_pago", "NEW.importe < 0"),
            ["aplicado"] = ("ven_documento_pago_aplicado", "NEW.tipo = 'reembolso'"),
            ["bitacora"] = ("core_bitacora", "NEW.entidad = 'pos_pago' AND NEW.accion = 'devolver'"),
            ["folio"] = ("ven_devolucion", "1 = 1"), // el folio ya se tomó y la devolución no se guarda: el folio debe volver
        };
        foreach (var paso in new[] { "inv", "pos", "aplicado", "folio", "evento", "bitacora" })
        {
            fallas.Paso = disparadores.ContainsKey(paso) ? null : paso;
            fallas.Limpiar();
            if (disparadores.TryGetValue(paso, out var d))
            {
                await e.EjecutarAsync($"CREATE TRIGGER prueba_falla_{paso} BEFORE INSERT ON {d.Tabla} FOR EACH ROW IF {d.Cuando} THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla inyectada'; END IF");
            }

            var r = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)], autorizaciones: [autorizacion]), clave: "falla-" + paso);
            if (d.Tabla is not null)
            {
                await e.EjecutarAsync($"DROP TRIGGER prueba_falla_{paso}");
            }

            Assert.True(r.Estado == HttpStatusCode.InternalServerError, paso + ": " + r.Texto);
            Assert.Equal(0, await NegativosAsync(w));
            Assert.Equal(0, await e.ContarAsync("ven_devolucion"));
            Assert.Equal(0, await e.ContarAsync("ven_documento_pago_aplicado", "tipo = 'reembolso'"));
            Assert.Equal(existencia, await e.ExistenciaAsync(w.M.Producto, w.M.T.Almacen));
            Assert.Equal(eventos, await e.ContarAsync("syn_bandeja_salida", "tipo IN ('pos.pago.devuelto', 'ven.devolucion.registrada')"));
            Assert.Equal(folio, await e.FolioSiguienteAsync());
        }

        // Sin la falla, la misma autorización sigue sirviendo: no se gastó en los intentos revertidos.
        fallas.Paso = null;
        var bien = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)], autorizaciones: [autorizacion]), clave: "falla-ninguna");
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
        Assert.Equal(1, await NegativosAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_una_autorizacion_sirve_una_sola_vez_y_sin_el_permiso_de_la_operacion_no_se_reembolsa()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var (doc, venta) = await VenderAsync(w, 2m, MarcoDeCobro.Pago("efectivo", 200m));
        var pEf = PagoDe(venta, "efectivo");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();

        // El cajero de la venta no tiene el permiso de devolver: 403, y nada se mueve.
        var sinPermiso = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)]), token: w.M.Cajero);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        // Sin autorización: 428 con la solicitud; el cajero no se autoriza solo (no tiene el permiso de autorizar) y la solicitud sigue sin aprobar.
        var pedida = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)]));
        Assert.Equal(HttpStatusCode.PreconditionRequired, pedida.Estado);
        var propia = await w.M.E.PublicarAsync($"/api/v1/core/autorizaciones/{pedida.Propiedad("solicitudId")}/aprobar", w.Atiende, new { motivo = "Me autorizo yo" });
        Assert.Equal(HttpStatusCode.Forbidden, propia.Estado);
        var autorizacion = await AutorizarAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)]));
        var primera = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)], autorizaciones: [autorizacion]));
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);

        // Una autorización de otro documento (mismo importe, mismas piezas) no sirve para este: va ligada al documento.
        var (otroDoc, otraVenta) = await VenderAsync(w, 2m, MarcoDeCobro.Pago("efectivo", 200m));
        var deOtro = await AutorizarAsync(w, Devolucion(w, otroDoc, otraVenta.Cuerpo.GetProperty("version").GetInt32(), 1m, [R("efectivo", 100m, PagoDe(otraVenta, "efectivo"))]));
        var ajena = await PostAsync(w, Devolucion(w, doc, version + 1, 1m, [R("efectivo", 100m, pEf)], autorizaciones: [deOtro]));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.autorizacion.no_valida"), (ajena.Estado, ajena.Codigo));

        // La misma autorización otra vez, para otro contenido (la otra unidad): no vale.
        var otra = await PostAsync(w, Devolucion(w, doc, version + 1, 1m, [R("efectivo", 100m, pEf)], autorizaciones: [autorizacion]));
        Assert.True(otra.Estado == HttpStatusCode.UnprocessableEntity, otra.Texto);
        Assert.Equal("core.autorizacion.no_valida", otra.Codigo);
        Assert.Equal(1, await NegativosAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_dos_devoluciones_a_la_vez_del_mismo_documento_nunca_devuelven_mas_de_lo_pagado()
    {
        var w = await PrepararAsync(fondoDeQuienAtiende: 500m);
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 2m, MarcoDeCobro.Pago("efectivo", 200m));
        var pEf = PagoDe(venta, "efectivo");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var a1 = await AutorizarAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)]));
        var a2 = await AutorizarAsync(w, Devolucion(w, doc, version, 2m, [R("efectivo", 200m, pEf)]));

        var uno = PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100m, pEf)], autorizaciones: [a1]), clave: "carrera-1");
        var dos = PostAsync(w, Devolucion(w, doc, version, 2m, [R("efectivo", 200m, pEf)], autorizaciones: [a2]), clave: "carrera-2");
        var resultados = await Task.WhenAll(uno, dos);

        Assert.Equal(1, resultados.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.DoesNotContain(resultados, r => (int)r.Estado >= 500);
        var devuelto = -await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(importe), 0) FROM pos_pago WHERE importe < 0");
        Assert.True(devuelto is 100m or 200m, devuelto.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(devuelto, await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(importe_reembolsado), 0) FROM ven_devolucion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_un_reembolso_y_un_cobro_a_la_vez_en_el_mismo_turno_no_se_bloquean_y_el_efectivo_cuadra()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var (doc, venta) = await VenderAsync(w, 1m, MarcoDeCobro.Pago("efectivo", 100m));
        var pEf = PagoDe(venta, "efectivo");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var pendiente = await w.M.PendienteAsync(w.Atiende);
        var autorizacion = await AutorizarAsync(w, Cancelacion(w, doc, version, [R("efectivo", 100m, pEf)]));

        var reembolso = PostAsync(w, Cancelacion(w, doc, version, [R("efectivo", 100m, pEf)], autorizaciones: [autorizacion]), clave: "rv-1");
        var cobro = w.M.CobrarAsync(w.Atiende, pendiente, [MarcoDeCobro.Pago("efectivo", 100m)], clave: "rv-2");
        var resultados = await Task.WhenAll(reembolso, cobro);

        Assert.Equal(HttpStatusCode.Created, resultados[0].Estado);
        Assert.True(resultados[1].Estado == HttpStatusCode.Created, resultados[1].Texto);
        Assert.Equal(100m, await EfectivoEsperadoAsync(w, w.Turno2));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_los_datos_mal_formados_y_los_tipos_que_no_son_de_esta_entrega_se_rechazan_sin_tocar_nada()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var inexistente = await PostAsync(w, Cancelacion(w, EscenarioVentas.NuevoId(), 1, [R("efectivo", 10m, EscenarioVentas.NuevoId())]));
        Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
        var abono = await PostAsync(w, new { tipo = "abono", operacionId = EscenarioVentas.NuevoId(), documentoId = EscenarioVentas.NuevoId(), version = 1, reembolsos = new[] { R("efectivo", 10m, EscenarioVentas.NuevoId()) } });
        // Desde IT-283 la caja sí revierte abonos: sin fin.abono.registrar es 403 (el recorrido completo está en ReversaDeAbonoPorCajaPruebas). Un tipo desconocido sigue siendo 422.
        Assert.Equal(HttpStatusCode.Forbidden, abono.Estado);
        var desconocido = await PostAsync(w, new { tipo = "otro", operacionId = EscenarioVentas.NuevoId(), documentoId = EscenarioVentas.NuevoId(), version = 1, reembolsos = new[] { R("efectivo", 10m, EscenarioVentas.NuevoId()) } });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (desconocido.Estado, desconocido.Codigo));
        var vacio = await PostAsync(w, Cancelacion(w, EscenarioVentas.NuevoId(), 1, []));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (vacio.Estado, vacio.Codigo));
        Assert.Equal(0, await NegativosAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_un_reembolso_y_el_corte_del_mismo_turno_a_la_vez_cuadran_el_esperado_gane_quien_gane()
    {
        var w = await PrepararAsync(fondoDeQuienAtiende: 100m);
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 1m, MarcoDeCobro.Pago("efectivo", 100m));
        var pEf = PagoDe(venta, "efectivo");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var autorizacion = await AutorizarAsync(w, Cancelacion(w, doc, version, [R("efectivo", 100m, pEf)]));
        var turnoVersion = (await e.ObtenerAsync($"/api/v1/pos/turnos/{w.Turno2}", w.Atiende)).Cuerpo.GetProperty("version").GetInt32();

        // Quien atiende declara lo que hay antes del reembolso (el fondo): cuadra solo si el corte gana.
        RespuestaHttp? reembolso = null, corte = null;
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var transaccion = await conexion.BeginTransactionAsync();
            await using (var orden = new MySqlCommand($"SELECT id FROM pos_turno WHERE id = UUID_TO_BIN('{w.Turno2}') FOR UPDATE", conexion, transaccion))
            {
                _ = await orden.ExecuteScalarAsync();
            }

            var tareas = new[]
            {
                Task.Run(async () => reembolso = await PostAsync(w, Cancelacion(w, doc, version, [R("efectivo", 100m, pEf)], autorizaciones: [autorizacion]), clave: "rc-1")),
                Task.Run(async () => corte = await e.CorteAsync(w.Atiende, w.Turno2, turnoVersion, 100m)),
            };
            await EsperarBloqueadasAsync(e, 2);
            Assert.All(tareas, t => Assert.False(t.IsCompleted, "Una operación terminó sin esperar el turno."));
            await transaccion.CommitAsync();
            await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(90));
        }

        Assert.DoesNotContain(new[] { reembolso!, corte! }, r => (int)r.Estado >= 500);
        var cerrados = await e.ContarAsync("pos_corte", "tipo = 'corte'");
        var negativos = await NegativosAsync(w);
        if (corte!.Estado == HttpStatusCode.Created)
        {
            // Ganó el corte: el turno quedó cerrado con lo que había y el reembolso no entró en él.
            Assert.Equal((1L, 0L), (cerrados, negativos));
            Assert.NotEqual(HttpStatusCode.Created, reembolso!.Estado);
        }
        else
        {
            // Ganó el reembolso: el corte con el fondo ya no cuadra y no cierra; el esperado quedó en cero, al centavo.
            Assert.Equal((HttpStatusCode.Created, 0L, 1L), (reembolso!.Estado, cerrados, negativos));
            Assert.Equal(HttpStatusCode.PreconditionRequired, corte.Estado);
            Assert.Equal(0m, await EfectivoEsperadoAsync(w, w.Turno2));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_con_FIN_deshabilitado_una_venta_de_contado_se_reembolsa_en_su_forma_y_cuadra_el_turno()
    {
        var w = await PrepararAsync(fondoDeQuienAtiende: 100m);
        using var marco = w.M;
        var e = w.M.E;
        var (doc, venta) = await VenderAsync(w, 1m, MarcoDeCobro.Pago("efectivo", 60.50m), MarcoDeCobro.Pago("tarjeta", 39.50m, "APR-3"));
        var pEf = PagoDe(venta, "efectivo");
        var pTar = PagoDe(venta, "tarjeta");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var reembolsos = new[] { R("efectivo", 60.50m, pEf), R("tarjeta", 39.50m, pTar, "REF-FIN") };
        var autorizacion = await AutorizarAsync(w, Cancelacion(w, doc, version, reembolsos));
        await e.EjecutarAsync(
            $"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en) VALUES (UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'fin', 0, UTC_TIMESTAMP(3)) "
            + "ON DUPLICATE KEY UPDATE habilitado = 0");

        var r = await PostAsync(w, Cancelacion(w, doc, version, reembolsos, autorizaciones: [autorizacion]));

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(2, await NegativosAsync(w));
        Assert.Equal(100m - 60.50m, await EfectivoEsperadoAsync(w, w.Turno2));
    }

    private static async Task<(string Doc, RespuestaHttp Venta)> VenderConAsync(Mundo w, string producto, decimal precio, decimal cantidad, params object[] pagos)
    {
        var doc = EscenarioVentas.NuevoId();
        var cuerpo = new { documentoId = doc, lineas = new[] { new { lineaId = Guid.Parse(doc), conceptoId = producto, cantidad } }, totalEsperado = precio * cantidad, aCredito = false, pagos };
        var r = await w.M.E.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", w.M.Cajero, cuerpo, null);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (doc, r);
    }

    private static async Task<decimal> SumaDeTurnoAsync(Mundo w, string turno) =>
        await w.M.E.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(importe), 0) FROM pos_pago WHERE turno_id = UUID_TO_BIN('{turno}')");

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_con_cambio_y_otra_forma_de_pago_el_tope_del_efectivo_es_lo_que_quedo_en_caja_y_el_turno_baja_solo_eso()
    {
        var w = await PrepararAsync(fondoDeQuienAtiende: 100m);
        using var marco = w.M;
        var producto = await w.M.E.ProductoAsync(w.M.T, "ATO-37", 100.37m, existencia: 50m);
        // Total 100.37: tarjeta 40.00 y efectivo 100.37 (cambio 40.00): en caja quedaron 60.37 de efectivo y 40.00 de tarjeta.
        var (doc, venta) = await VenderConAsync(w, producto, 100.37m, 1m, MarcoDeCobro.Pago("tarjeta", 40.00m, "APR-9"), MarcoDeCobro.Pago("efectivo", 100.37m));
        var pEf = PagoDe(venta, "efectivo");
        var pTar = PagoDe(venta, "tarjeta");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var turno1 = await EfectivoEsperadoAsync(w, w.Turno1);
        Assert.Equal(60.37m, turno1);
        var autorizacion = await AutorizarAsync(w, Cancelacion(w, doc, version, [R("efectivo", 60.37m, pEf), R("tarjeta", 40.00m, pTar, "R-9")]));

        // Más efectivo que el neto (todo el total en efectivo): 422 con lo reembolsable, sin pagos negativos ni documento cambiado.
        var mas = await PostAsync(w, Cancelacion(w, doc, version, [R("efectivo", 100.37m, pEf)], autorizaciones: [autorizacion]));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.reembolso.excede_pagado"), (mas.Estado, mas.Codigo));
        Assert.Equal(60.37m, mas.Cuerpo.GetProperty("reembolsable").GetDecimal());
        Assert.Equal(pEf, mas.Propiedad("pagoId"));
        Assert.Equal(0, await NegativosAsync(w));
        Assert.Equal(0, await w.M.E.ContarAsync("ven_cancelacion"));
        Assert.Equal(version, (await w.M.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", w.Atiende)).Cuerpo.GetProperty("version").GetInt32());

        // Repartido bien: 60.37 en efectivo y 40.00 en tarjeta; el esperado de quien atiende baja solo 60.37.
        var bien = await PostAsync(w, Cancelacion(w, doc, version, [R("efectivo", 60.37m, pEf), R("tarjeta", 40.00m, pTar, "R-9")], autorizaciones: [autorizacion]));
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
        Assert.Equal(2, await NegativosAsync(w));
        Assert.Equal(100m - 60.37m, await EfectivoEsperadoAsync(w, w.Turno2));
        Assert.Equal(turno1, await EfectivoEsperadoAsync(w, w.Turno1));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_dos_cobros_en_turnos_distintos_devueltos_en_dos_partes_por_un_tercer_cajero_salen_de_su_turno_y_respetan_orden_y_topes()
    {
        var w = await PrepararAsync(fondoDeQuienAtiende: 0m);
        using var marco = w.M;
        var e = w.M.E;
        var producto = await e.ProductoAsync(w.M.T, "ATO-37", 100.37m, existencia: 50m);
        var doc = EscenarioVentas.NuevoId();
        var pendiente = await e.VenderAsync(w.M.Cajero, doc, [new(producto, 2m)], 200.74m);
        Assert.True(pendiente.Estado == HttpStatusCode.Created, pendiente.Texto);
        var c1 = await w.M.CobrarAsync(w.M.Cajero, doc, [MarcoDeCobro.Pago("efectivo", 50.11m)]);
        Assert.True(c1.Estado == HttpStatusCode.Created, c1.Texto);
        // El reloj de la prueba es fijo: el primer cobro se manda una hora atrás para que haya un antes y un después.
        await e.EjecutarAsync("UPDATE pos_pago SET creado_en = DATE_SUB(creado_en, INTERVAL 1 HOUR)");
        var turnoVersion = (await e.ObtenerAsync($"/api/v1/pos/turnos/{w.Turno1}", w.M.Cajero)).Cuerpo.GetProperty("version").GetInt32();
        var corte = await e.CorteAsync(w.M.Cajero, w.Turno1, turnoVersion, 50.11m);
        Assert.True(corte.Estado == HttpStatusCode.Created, corte.Texto);
        var c2 = await w.M.CobrarAsync(w.Atiende, doc, [MarcoDeCobro.Pago("tarjeta", 150.63m, "APR-2")]);
        Assert.True(c2.Estado == HttpStatusCode.Created, c2.Texto);
        var pEf = PagoDe(c1, "efectivo");
        var pTar = PagoDe(c2, "tarjeta");

        // Un tercer cajero, con su propio turno y fondo, devuelve.
        var tercero = await e.ConPermisosAsync("tercero", [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(["ven.venta.cancelar", "ven.devolucion.registrar"]).Distinct()]);
        var turno3 = await w.M.TurnoAbiertoAsync(tercero, w.M.Caja1, 300m);
        var v3 = w with { Atiende = tercero };
        var d = (await e.ObtenerAsync($"/api/v1/ven/documentos/{doc}", tercero)).Cuerpo;
        var linea = d.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var version = d.GetProperty("version").GetInt32();
        var antes1 = await SumaDeTurnoAsync(w, w.Turno1);
        var antes2 = await SumaDeTurnoAsync(w, w.Turno2);
        var a1 = await AutorizarAsync(v3, Devolucion(v3, doc, version, 1m, [R("efectivo", 50.11m, pEf), R("tarjeta", 50.26m, pTar, "R-1")], linea: linea));

        // Parte 1: más efectivo que lo cobrado primero (tope del pago) y la tarjeta antes que el efectivo (orden): ninguna pasa.
        var tope = await PostAsync(v3, Devolucion(v3, doc, version, 1m, [R("efectivo", 60.00m, pEf), R("tarjeta", 40.37m, pTar, "R-1")], autorizaciones: [a1], linea: linea));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.reembolso.excede_pagado"), (tope.Estado, tope.Codigo));
        Assert.Equal(50.11m, tope.Cuerpo.GetProperty("reembolsable").GetDecimal());
        var alReves = await PostAsync(v3, Devolucion(v3, doc, version, 1m, [R("tarjeta", 100.37m, pTar, "R-1")], autorizaciones: [a1], linea: linea));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.reembolso.orden_no_valido"), (alReves.Estado, alReves.Codigo));
        Assert.Equal(0, await NegativosAsync(w));

        var p1 = await PostAsync(v3, Devolucion(v3, doc, version, 1m, [R("efectivo", 50.11m, pEf), R("tarjeta", 50.26m, pTar, "R-1")], autorizaciones: [a1], linea: linea));
        Assert.True(p1.Estado == HttpStatusCode.Created, p1.Texto);

        // Parte 2: lo que queda de la tarjeta (150.63 - 50.26), y un centavo más no se acepta.
        var version2 = (await e.ObtenerAsync($"/api/v1/ven/documentos/{doc}", tercero)).Cuerpo.GetProperty("version").GetInt32();
        var a2 = await AutorizarAsync(v3, Devolucion(v3, doc, version2, 1m, [R("tarjeta", 100.37m, pTar, "R-2")], linea: linea));
        var centavo = await PostAsync(v3, Devolucion(v3, doc, version2, 1m, [R("tarjeta", 100.38m, pTar, "R-2")], autorizaciones: [a2], linea: linea));
        Assert.True(centavo.Estado == HttpStatusCode.UnprocessableEntity, centavo.Texto);
        Assert.Equal(2, await NegativosAsync(w));
        var p2 = await PostAsync(v3, Devolucion(v3, doc, version2, 1m, [R("tarjeta", 100.37m, pTar, "R-2")], autorizaciones: [a2], linea: linea));
        Assert.True(p2.Estado == HttpStatusCode.Created, p2.Texto);

        // Lo devuelto salió del turno del tercero; los turnos de los dos cobros no cambiaron.
        Assert.Equal(-200.74m, await SumaDeTurnoAsync(w, turno3));
        Assert.Equal(antes1, await SumaDeTurnoAsync(w, w.Turno1));
        Assert.Equal(antes2, await SumaDeTurnoAsync(w, w.Turno2));
        Assert.Equal(300m - 50.11m, await EfectivoEsperadoAsync(w, turno3));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN003_dos_reembolsos_a_la_vez_del_mismo_pago_con_traslape_real_uno_pasa_el_otro_recibe_su_error_y_no_se_devuelve_mas_de_lo_pagado()
    {
        var w = await PrepararAsync(fondoDeQuienAtiende: 500m);
        using var marco = w.M;
        var e = w.M.E;
        var producto = await e.ProductoAsync(w.M.T, "ATO-37", 100.37m, existencia: 50m);
        var (doc, venta) = await VenderConAsync(w, producto, 100.37m, 2m, MarcoDeCobro.Pago("efectivo", 200.74m));
        var pEf = PagoDe(venta, "efectivo");
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var a1 = await AutorizarAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100.37m, pEf)]));
        var a2 = await AutorizarAsync(w, Devolucion(w, doc, version, 2m, [R("efectivo", 200.74m, pEf)]));
        var turnoVersion = (await e.ObtenerAsync($"/api/v1/pos/turnos/{w.Turno2}", w.Atiende)).Cuerpo.GetProperty("version").GetInt32();
        Assert.True(turnoVersion >= 1);

        RespuestaHttp? uno = null, dos = null;
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var transaccion = await conexion.BeginTransactionAsync();
            await using (var orden = new MySqlCommand($"SELECT id FROM pos_turno WHERE id = UUID_TO_BIN('{w.Turno2}') FOR UPDATE", conexion, transaccion))
            {
                _ = await orden.ExecuteScalarAsync();
            }

            var tareas = new[]
            {
                Task.Run(async () => uno = await PostAsync(w, Devolucion(w, doc, version, 1m, [R("efectivo", 100.37m, pEf)], autorizaciones: [a1]), clave: "tr-1")),
                Task.Run(async () => dos = await PostAsync(w, Devolucion(w, doc, version, 2m, [R("efectivo", 200.74m, pEf)], autorizaciones: [a2]), clave: "tr-2")),
            };
            await EsperarBloqueadasAsync(e, 2);
            Assert.All(tareas, t => Assert.False(t.IsCompleted, "Una operación terminó sin esperar el turno."));
            await transaccion.CommitAsync();
            await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(90));
        }

        var resultados = new[] { uno!, dos! };
        Assert.DoesNotContain(resultados, r => (int)r.Estado >= 500);
        Assert.Equal(1, resultados.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.Equal(1, resultados.Count(r => (int)r.Estado is >= 400 and < 500));
        var devuelto = -await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(importe), 0) FROM pos_pago WHERE importe < 0");
        Assert.True(devuelto is 100.37m or 200.74m, devuelto.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(devuelto, await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(importe_reembolsado), 0) FROM ven_devolucion"));
        Assert.Equal(500m - devuelto, await EfectivoEsperadoAsync(w, w.Turno2));
    }

    private static async Task EsperarBloqueadasAsync(EscenarioDeSesion e, int esperas)
    {
        var baseDeDatos = await e.ConsultarEscalarAsync<string>("SELECT DATABASE()");
        for (var i = 0; i < 300; i++)
        {
            var n = await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}'");
            if (n >= esperas)
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"No llegaron a esperar {esperas} transacciones.");
    }
}
