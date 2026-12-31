using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-040: confirmar una venta de mostrador por <c>POST /ven/documentos</c> (SPEC-VEN-001 §6.1). Criterios 6 (repetir), 8 (copia de lo vendido), 9 (costo) y 10 (aislamiento),
/// más los pagos aplicados de <c>IPagosDeDocumento</c>. Datos ficticios.
/// </summary>
public sealed class ConfirmacionDeVentaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync(bool conFinanzas = false) => EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, conFinanzas: conFinanzas);

    [Fact(Timeout = 180_000)]
    public async Task AC_VEN_01_una_venta_se_confirma_de_una_vez_con_folio_inventario_copia_bitacora_y_evento()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var balata = await e.ProductoAsync(t, "BAL-100", 19.99m, existencia: 10m, costo: 12m);
        var servicio = await e.ProductoAsync(t, "SRV-1", 150m, tipo: "servicio");
        var cliente = await e.ClienteAsync(t, "Transportes Ficticios del Sur", new { descuentoPorcentaje = 8m, version = 0 });
        LineaDePrueba[] lineas = [new(balata, 3m), new(servicio, 1m)];
        var documentoId = EscenarioVentas.NuevoId();

        var calculo = await e.CalcularAsync(t.Admin, lineas, cliente);
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        Assert.Equal(193.17m, calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal());
        Assert.Equal(0, await e.ContarAsync("ven_documento"));

        var r = await e.VenderAsync(t.Admin, documentoId, lineas, 193.17m, cliente);

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal($"/api/v1/ven/documentos/{documentoId}", r.Original.Headers.Location?.ToString());
        var v = r.Cuerpo;
        Assert.Equal((documentoId, "S1V-000001", "confirmado", true), (v.GetProperty("id").GetString(), v.GetProperty("folio").GetString(), v.GetProperty("estado").GetString(), v.GetProperty("preciosConImpuesto").GetBoolean()));
        Assert.Equal((166.53m, 16.80m, 26.64m, 193.17m), (v.GetProperty("subtotal").GetDecimal(), v.GetProperty("descuentoTotal").GetDecimal(), v.GetProperty("impuestos").GetDecimal(), v.GetProperty("total").GetDecimal()));
        Assert.Equal((false, 0m, 0m, 0m, 193.17m, 1), (v.GetProperty("aCredito").GetBoolean(), v.GetProperty("importeACredito").GetDecimal(), v.GetProperty("importePagado").GetDecimal(), v.GetProperty("cambio").GetDecimal(), v.GetProperty("saldoPorPagar").GetDecimal(), v.GetProperty("version").GetInt32()));
        Assert.Equal([55.1724m, 138m], v.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("importe").GetDecimal()));
        Assert.Equal([lineas[0].Id, lineas[1].Id], v.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("lineaId").GetString()!));

        // Inventario: una salida por la línea con existencias, con la línea como origen; el servicio no mueve nada (BR-CAT-005).
        Assert.Equal(7m, await e.ExistenciaAsync(balata, t.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"tipo = 'salida_venta' AND origen_tipo = 'ven.documento_linea' AND origen_id = UUID_TO_BIN('{documentoId}') AND origen_linea_id = UUID_TO_BIN('{lineas[0].Id}')"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();

        // Documento guardado: totales a centavos, líneas a seis decimales, fecha local y saldo completo (pendiente de cobro).
        Assert.Equal(1, await e.ContarAsync("ven_documento", "total = 193.17 AND saldo_por_pagar = 193.17 AND importe_pagado = 0 AND a_credito = 0 AND fecha_local = '2026-11-30' AND folio_serie = 'S1V-' AND folio_numero = 1"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", "importe = 55.172400 AND base = 47.562414 AND descuento_tipo = 'cliente' AND descuento_porcentaje = 8 AND costo_unitario = 12 AND unidad_clave = 'PZA'"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", "tipo_concepto = 'servicio' AND costo_unitario IS NULL AND almacen_id IS NULL"));
        Assert.Equal(2, await e.ContarAsync("ven_documento_linea_impuesto", "clave = 'IVA16' AND tasa = 16"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea_impuesto", "monto = 7.609986"));

        // Bitácora y eventos, en la misma transacción. Nació con saldo: no hay «pagado».
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'ven_documento' AND entidad_id = UUID_TO_BIN('{documentoId}') AND accion = 'confirmar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.confirmado'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo IN ('ven.documento.pagado', 'ven.documento.saldo_actualizado')"));
        var evento = JsonElement.Parse(await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'ven.documento.confirmado'"));
        Assert.Equal(("S1V-000001", "S1V-", 1L, "confirmado", "principal", 193.17m, 193.17m, 0m), (
            evento.GetProperty("folio").GetString(), evento.GetProperty("folioSerie").GetString(), evento.GetProperty("folioNumero").GetInt64(), evento.GetProperty("estado").GetString(),
            evento.GetProperty("clase").GetString(), evento.GetProperty("total").GetDecimal(), evento.GetProperty("saldoPorPagar").GetDecimal(), evento.GetProperty("importePagado").GetDecimal()));
        Assert.Equal(2, evento.GetProperty("lineas").GetArrayLength());
        Assert.Equal(12m, evento.GetProperty("lineas")[0].GetProperty("costoUnitario").GetDecimal());

        // La siguiente venta toma el folio siguiente, sin huecos.
        var otra = await e.CalcularYVenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(servicio, 2m)]);
        Assert.True(otra.Estado == HttpStatusCode.Created, otra.Texto);
        Assert.Equal("S1V-000002", otra.Propiedad("folio"));

        // Consulta: el detalle con su copia y la lista de lo más reciente a lo más antiguo.
        var detalle = await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", t.Admin);
        Assert.True(detalle.Estado == HttpStatusCode.OK, detalle.Texto);
        var d = detalle.Cuerpo;
        Assert.Equal(("Transportes Ficticios del Sur", "Persona admin", "principal", 193.17m), (
            d.GetProperty("cliente").GetProperty("nombre").GetString(), d.GetProperty("vendedor").GetProperty("nombre").GetString(), d.GetProperty("clase").GetString(), d.GetProperty("saldoPorPagar").GetDecimal()));
        var l0 = d.GetProperty("lineas")[0];
        Assert.Equal(("BAL-100", "Artículo BAL-100", "PZA", 19.99m, "cliente", 8m, 4.7976m, 18.3908m, 12m), (
            l0.GetProperty("codigo").GetString(), l0.GetProperty("descripcion").GetString(), l0.GetProperty("unidad").GetProperty("clave").GetString(), l0.GetProperty("precioLista").GetDecimal(),
            l0.GetProperty("descuento").GetProperty("tipo").GetString(), l0.GetProperty("descuento").GetProperty("porcentaje").GetDecimal(), l0.GetProperty("descuento").GetProperty("monto").GetDecimal(),
            l0.GetProperty("precioAplicado").GetDecimal(), l0.GetProperty("costoUnitario").GetDecimal()));
        Assert.Equal(24.31m, l0.GetProperty("margen").GetDecimal()); // (47.562414 ÷ 3 − 12) ÷ (47.562414 ÷ 3)
        var lista = await e.ObtenerAsync("/api/v1/ven/documentos?pendienteDeCobro=true", t.Admin);
        Assert.Equal(["S1V-000002", "S1V-000001"], lista.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("folio").GetString()!));
        Assert.Equal(2, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync($"/api/v1/ven/documentos?clienteId={cliente}&aCredito=false&estado=confirmado&orden=creadoEn", t.Admin)).Cuerpo.GetProperty("total").GetInt32());

        // Un documento confirmado no se edita ni se borra (BR-CORE-005).
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EliminarAsync($"/api/v1/ven/documentos/{documentoId}", t.Admin)).Estado);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.ReemplazarAsync($"/api/v1/ven/documentos/{documentoId}", t.Admin, new { })).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task Criterio_6_repetir_el_mismo_documento_devuelve_la_misma_venta_con_otro_contenido_es_409_y_nunca_hay_dos_folios()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "REP-1", 100m, existencia: 10m);
        LineaDePrueba[] lineas = [new(producto, 2m)];
        var documentoId = EscenarioVentas.NuevoId();

        var primera = await e.VenderAsync(t.Admin, documentoId, lineas, 200m, clave: "clave-uno");
        var mismaClave = await e.VenderAsync(t.Admin, documentoId, lineas, 200m, clave: "clave-uno");
        var otraClave = await e.VenderAsync(t.Admin, documentoId, lineas, 200m, clave: "clave-dos");
        var sinClave = await e.VenderAsync(t.Admin, documentoId, lineas, 200m);

        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        Assert.All(new[] { mismaClave, otraClave, sinClave }, r =>
        {
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            Assert.Equal(primera.Propiedad("folio"), r.Propiedad("folio"));
            Assert.Equal(primera.Texto, r.Texto);
        });

        // Otro contenido con el mismo documentoId: 409 con el documento y su folio, sea cual sea la clave.
        var otraCantidad = await e.VenderAsync(t.Admin, documentoId, [new(producto, 3m, LineaId: lineas[0].Id)], 300m, clave: "clave-tres");
        var otroTotal = await e.VenderAsync(t.Admin, documentoId, lineas, 201m);
        Assert.All(new[] { otraCantidad, otroTotal }, r =>
        {
            Assert.Equal(HttpStatusCode.Conflict, r.Estado);
            Assert.Equal("ven.documento.ya_confirmado", r.Codigo);
            Assert.Equal((documentoId, "S1V-000001"), (r.Propiedad("documentoId"), r.Propiedad("folio")));
        });

        // Un lineaId de otro documento no se reutiliza.
        var lineaAjena = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m, LineaId: lineas[0].Id)], 100m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (lineaAjena.Estado, lineaAjena.Codigo));
        var repetida = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m, LineaId: lineas[0].Id), new(producto, 1m, LineaId: lineas[0].Id)], 200m);
        Assert.Equal("core.datos_invalidos", repetida.Codigo);

        Assert.Equal(1, await e.ContarAsync("ven_documento"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea"));
        Assert.Equal(2L, await e.FolioSiguienteAsync());
        Assert.Equal(8m, await e.ExistenciaAsync(producto, t.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.confirmado'"));

        // Respuesta perdida y terminal reiniciada: el documento se consulta por su id; uno que no se guardó responde 404.
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", t.Admin)).Estado);
        var noGuardado = await e.ObtenerAsync($"/api/v1/ven/documentos/{EscenarioVentas.NuevoId()}", t.Admin);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (noGuardado.Estado, noGuardado.Codigo));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_VEN_007_cambiar_despues_el_precio_el_nombre_o_el_costo_no_altera_la_venta()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "COP-1", 250m, existencia: 5m, costo: 100m, nombre: "Amortiguador ficticio");
        var documentoId = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await e.VenderAsync(t.Admin, documentoId, [new(producto, 2m)], 500m)).Estado);
        var antes = (await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", t.Admin)).Texto;

        // Después de vender: precio nuevo, otro nombre, otro código, costo promedio distinto y el impuesto con otra tasa.
        e.Reloj.Avanzar(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(t.Admin, producto, t.Lista, 999m)).Estado);
        var concepto = await e.ObtenerAsync($"/api/v1/cat/conceptos/{producto}", t.Admin);
        var cambio = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{producto}", t.Admin, new { nombre = "Nombre cambiado después", codigo = "COP-9", version = concepto.Cuerpo.GetProperty("version").GetInt32() });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        Assert.True((await e.EntradaAsync(t.Admin, producto, t.Almacen, 30m, 400m)).EsCorrecto);
        await e.EjecutarAsync("UPDATE cat_impuesto SET tasa = 8, nombre = 'Otro impuesto'");

        var despues = await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", t.Admin);
        Assert.Equal(antes, despues.Texto);
        var linea = despues.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(("COP-1", "Amortiguador ficticio", 250m, 500m, 100m, 16m, "IVA 16 %"), (
            linea.GetProperty("codigo").GetString(), linea.GetProperty("descripcion").GetString(), linea.GetProperty("precioLista").GetDecimal(), linea.GetProperty("importe").GetDecimal(),
            linea.GetProperty("costoUnitario").GetDecimal(), linea.GetProperty("impuestos")[0].GetProperty("tasa").GetDecimal(), linea.GetProperty("impuestos")[0].GetProperty("nombre").GetString()));
        Assert.Equal(500m, despues.Cuerpo.GetProperty("total").GetDecimal());

        // Una venta nueva sí toma el precio vigente (BR-CAT-002): con el total viejo responde «desactualizado» y trae el cálculo nuevo, sin costos.
        var vieja = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 2m)], 500m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.calculo.desactualizado"), (vieja.Estado, vieja.Codigo));
        Assert.Equal(1998m, vieja.Cuerpo.GetProperty("calculo").GetProperty("totales").GetProperty("total").GetDecimal());
        Assert.DoesNotContain("costo", vieja.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_VEN_03_Criterio_9_el_costo_y_el_margen_no_salen_sin_permiso_ni_en_errores_ni_en_el_428_ni_en_su_descripcion()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();

        // Costo 61.2345 y precio 116 con impuesto (100 sin él): margen 38.77 %. Con un mínimo de 47.31 %, el precio queda bajo el margen.
        var producto = await e.ProductoAsync(t, "CST-1", 116m, existencia: 5m, costo: 61.2345m);
        var margen = await e.ReemplazarAsync("/api/v1/cat/margenes-minimos", t.Admin, new { conceptoId = producto, porcentaje = 47.31m });
        Assert.True(margen.Estado is HttpStatusCode.Created or HttpStatusCode.OK, margen.Texto);
        var vendedor = await e.UsuarioAsync("vendedor", "ven.venta.crear");
        LineaDePrueba[] lineas = [new(producto, 1m)];
        var documentoId = EscenarioVentas.NuevoId();
        string[] prohibidos = ["61.23", "costo", "margen", "38.7", "47.31"];

        var calculo = await e.CalcularAsync(vendedor, lineas);
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        var pide = Assert.Single(calculo.Cuerpo.GetProperty("lineas")[0].GetProperty("requiereAutorizacion").EnumerateArray());
        Assert.Equal(("ven.margen.autorizar", 100m, "importe", 0m), (pide.GetProperty("accion").GetString(), pide.GetProperty("valorSolicitado").GetDecimal(), pide.GetProperty("unidad").GetString(), pide.GetProperty("limiteUsuario").GetDecimal()));
        Assert.All(prohibidos, p => Assert.DoesNotContain(p, calculo.Texto.Replace("\"importe\"", string.Empty, StringComparison.Ordinal).Replace("ven.margen.autorizar", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase));

        var requiere = await e.VenderAsync(vendedor, documentoId, lineas, 116m);
        Assert.Equal((HttpStatusCode.PreconditionRequired, "ven.margen.autorizar"), (requiere.Estado, requiere.Propiedad("accion")));
        Assert.Equal((100m, 0m, "importe"), (requiere.Cuerpo.GetProperty("valorSolicitado").GetDecimal(), requiere.Cuerpo.GetProperty("limiteUsuario").GetDecimal(), requiere.Propiedad("unidad")));
        Assert.All(prohibidos, p => Assert.DoesNotContain(p, requiere.Texto.Replace("ven.margen.autorizar", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase));
        var solicitud = await e.VolcarAsync("core_autorizacion");
        Assert.Contains("por debajo del mínimo permitido", solicitud, StringComparison.Ordinal);
        Assert.Contains("CST-1", solicitud, StringComparison.Ordinal);
        Assert.DoesNotContain("61.23", solicitud, StringComparison.Ordinal);
        Assert.DoesNotContain("38.7", solicitud, StringComparison.Ordinal);

        // DEC-148: el límite de ven.precio.autorizar es de porcentaje y no sirve para un margen; solo quien tiene ven.margen.autorizar (sin límite numérico) lo resuelve.
        var soloPrecio = await e.UsuarioConLimitesAsync("solo-precio", ["ven.precio.autorizar"], new Dictionary<string, decimal> { ["ven.precio.autorizar"] = 20m });
        var intento = await e.PublicarAsync($"/api/v1/core/autorizaciones/{requiere.Propiedad("solicitudId")}/aprobar", soloPrecio, new { motivo = "No debería poder" });
        Assert.NotEqual(HttpStatusCode.OK, intento.Estado);
        Assert.Equal(0, await e.ContarAsync("core_autorizacion", "estado = 'aprobada'"));
        var conMargen = await e.UsuarioConLimitesAsync("autoriza-margen", ["ven.margen.autorizar"]);
        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{requiere.Propiedad("solicitudId")}/aprobar", conMargen, new { motivo = "Autorizado en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var confirmada = await e.VenderAsync(vendedor, documentoId, lineas, 116m, autorizacionId: requiere.Propiedad("solicitudId"));
        Assert.True(confirmada.Estado == HttpStatusCode.Created, confirmada.Texto);
        Assert.All(prohibidos, p => Assert.DoesNotContain(p, confirmada.Texto.Replace("ven.margen.autorizar", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase));

        // El detalle: sin el permiso, costoUnitario y margen se omiten (no van en null); con él, salen.
        var sinPermiso = await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", vendedor);
        Assert.True(sinPermiso.Estado == HttpStatusCode.OK, sinPermiso.Texto);
        Assert.False(sinPermiso.Cuerpo.GetProperty("lineas")[0].TryGetProperty("costoUnitario", out _));
        Assert.False(sinPermiso.Cuerpo.GetProperty("lineas")[0].TryGetProperty("margen", out _));
        Assert.DoesNotContain("61.23", sinPermiso.Texto, StringComparison.Ordinal);
        var conCosto = await e.UsuarioAsync("consulta-costo", "rep.ventas.consultar", "cat.costo.consultar");
        var conPermiso = (await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", conCosto)).Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((61.2345m, 38.7655m), (conPermiso.GetProperty("costoUnitario").GetDecimal(), conPermiso.GetProperty("margen").GetDecimal()));
        var autorizacion = Assert.Single(conPermiso.GetProperty("autorizaciones").EnumerateArray());
        Assert.Equal(("ven.margen.autorizar", requiere.Propiedad("solicitudId"), "Persona autoriza-margen", false), (
            autorizacion.GetProperty("accion").GetString(), autorizacion.GetProperty("autorizacionId").GetString(), autorizacion.GetProperty("autorizador").GetProperty("nombre").GetString(),
            autorizacion.GetProperty("heredada").GetBoolean()));

        // La bitácora de la venta tampoco lleva el costo.
        Assert.DoesNotContain("61.23", await e.VolcarAsync("core_bitacora"), StringComparison.Ordinal);

        // Quien vende ve sus documentos; quien no tiene ningún permiso de ventas, ninguno.
        var (_, nadie) = await e.UsuarioSinPermisosConSesionAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", nadie)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/ven/documentos", nadie)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.CalcularAsync(nadie, lineas)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.VenderAsync(nadie, EscenarioVentas.NuevoId(), lineas, 116m)).Estado);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/ven/documentos", vendedor)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/ven/documentos", t.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/ven/documentos?folio=S1V-000001", t.Admin)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task Criterio_10_un_documento_de_otra_empresa_o_de_otra_sucursal_responde_404_y_no_se_lista_ni_se_cobra()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "AIS-1", 100m, existencia: 5m);
        var propio = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await e.VenderAsync(t.Admin, propio, [new(producto, 1m)], 100m)).Estado);
        var ajenos = new List<string>();
        foreach (var (empresa, sucursal) in new[] { (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId), (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId) })
        {
            var id = EscenarioVentas.NuevoId();
            ajenos.Add(id);
            var cliente = EscenarioVentas.NuevoId();
            await e.EjecutarAsync(
                "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
                + $"VALUES (UUID_TO_BIN('{cliente}'), UUID_TO_BIN('{empresa}'), 'fisica', 'Cliente ajeno', 'activo', 'cliente ajeno', UTC_TIMESTAMP(3))");
            await e.EjecutarAsync(
                "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, "
                + "saldo_por_pagar, fecha_local, huella, creado_en) "
                + $"SELECT UUID_TO_BIN('{id}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), 'XXV-', 1, 'XXV-000001', UUID_TO_BIN('{cliente}'), 'Cliente ajeno', id, 'USD', 1, 100, 0, 0, 100, 100, '2026-11-30', REPEAT('a', 64), UTC_TIMESTAMP(3) "
                + "FROM core_usuario LIMIT 1");
        }

        foreach (var ajeno in ajenos)
        {
            var r = await e.ObtenerAsync($"/api/v1/ven/documentos/{ajeno}", t.Admin);
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (r.Estado, r.Codigo));
            var detalle = await e.ComoAsync(t.Admin, async s => Plataforma.Compartido.Resultado.Correcto((await s.GetRequiredService<IConsultaDeDocumentos>().ObtenerAsync(Guid.Parse(ajeno), CancellationToken.None)) is null));
            Assert.True(detalle.Valor);
            var pago = await e.EnProcesoAsync(t.Admin, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(ajeno), Guid.CreateVersion7(), 10m, CancellationToken.None));
            Assert.Equal("core.no_existe", pago.Error!.Codigo);

            // Confirmar con el identificador de un documento ajeno no lo revela ni lo pisa: 409 sin folio y nada nuevo.
            var choque = await e.VenderAsync(t.Admin, ajeno, [new(producto, 1m)], 100m);
            Assert.Equal((HttpStatusCode.Conflict, "ven.documento.ya_confirmado"), (choque.Estado, choque.Codigo));
            Assert.Null(choque.Propiedad("folio"));
        }

        Assert.Equal(0, await e.ContarAsync("ven_documento", "saldo_por_pagar <> 100"));
        Assert.Equal(4m, await e.ExistenciaAsync(producto, t.Almacen));
        Assert.Equal(2L, await e.FolioSiguienteAsync());
        var lista = await e.ObtenerAsync("/api/v1/ven/documentos?folio=XXV-000001", t.Admin);
        Assert.Equal(0, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal([propio], (await e.ObtenerAsync("/api/v1/ven/documentos", t.Admin)).Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("id").GetString()!));
        var pendientes = await e.ComoAsync(t.Admin, async s => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<IConsultaDeDocumentos>().PendientesDeCobroAsync(new FiltroDePendientes(null, null, null, null, null), 1, 50, CancellationToken.None)));
        Assert.Equal([Guid.Parse(propio)], pendientes.Valor.Elementos.Select(x => x.DocumentoId));

        // Las reglas de descuento son de la empresa: una de otra empresa no existe.
        var reglaAjena = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO ven_regla_descuento (id, empresa_id, tipo, nombre, porcentaje, vigente_desde, creado_en) "
            + $"VALUES (UUID_TO_BIN('{reglaAjena}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'promocion', 'Promoción ajena', 50, '2020-01-01', UTC_TIMESTAMP(3))");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/ven/reglas-descuento/{reglaAjena}", t.Admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/ven/reglas-descuento/{reglaAjena}", t.Admin, new { porcentaje = 1m, version = 1 })).Estado);
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/ven/reglas-descuento", t.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(100m, (await e.CalcularAsync(t.Admin, [new(producto, 1m)])).Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal());
    }

    [Fact(Timeout = 180_000)]
    public async Task IPagosDeDocumento_aplica_pagos_parciales_es_idempotente_por_pago_y_publica_saldo_actualizado_o_pagado()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "PAG-1", 100m, existencia: 5m);
        var documento = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await e.VenderAsync(t.Admin, documento.ToString(), [new(producto, 3m)], 300m)).Estado);
        Task<Plataforma.Compartido.Resultado<PagoAplicado>> Aplicar(Guid pago, decimal importe, Guid? doc = null) =>
            e.EnProcesoAsync(t.Admin, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(doc ?? documento, pago, importe, CancellationToken.None));
        var (pagoUno, pagoDos) = (Guid.CreateVersion7(), Guid.CreateVersion7());

        var excede = await Aplicar(Guid.CreateVersion7(), 300.01m);
        var parcial = await Aplicar(pagoUno, 120.50m);
        var repetido = await Aplicar(pagoUno, 120.50m);
        var conOtroImporte = await Aplicar(pagoUno, 10m);

        Assert.Equal("ven.documento.pago_excede_saldo", excede.Error!.Codigo);
        Assert.Equal((179.50m, false), (parcial.Valor.SaldoPorPagar, parcial.Valor.Pagado));
        Assert.Equal((179.50m, false), (repetido.Valor.SaldoPorPagar, repetido.Valor.Pagado));
        Assert.Equal("core.datos_invalidos", conOtroImporte.Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("ven_documento", "importe_pagado = 120.50 AND saldo_por_pagar = 179.50 AND version = 2"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.saldo_actualizado'"));

        // Dos pagos a la vez sobre el mismo saldo: el documento se bloquea y no se rebasa.
        var aLaVez = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Aplicar(Guid.CreateVersion7(), 100m)));
        Assert.Equal(1, aLaVez.Count(r => r.EsCorrecto));
        Assert.All(aLaVez.Where(r => !r.EsCorrecto), r => Assert.Equal("ven.documento.pago_excede_saldo", r.Error!.Codigo));

        var ultimo = await Aplicar(pagoDos, 79.50m);
        Assert.Equal((0m, true), (ultimo.Valor.SaldoPorPagar, ultimo.Valor.Pagado));
        var sinSaldo = await Aplicar(Guid.CreateVersion7(), 1m);
        Assert.Equal("ven.documento.sin_saldo", sinSaldo.Error!.Codigo);
        Assert.Equal(0m, Convert.ToDecimal(sinSaldo.Error.Datos!["saldoPorPagar"], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal((0m, true), ((await Aplicar(pagoDos, 79.50m)).Valor.SaldoPorPagar, true));

        // «pagado» sustituye a «saldo_actualizado» en el cambio que deja el saldo en cero: nunca los dos por el mismo cambio.
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.saldo_actualizado'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.pagado'"));
        var pagado = JsonElement.Parse(await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'ven.documento.pagado'"));
        Assert.Equal((300m, 0m, false, "pago", pagoDos.ToString(), 79.50m, 4), (
            pagado.GetProperty("importePagado").GetDecimal(), pagado.GetProperty("saldoPorPagar").GetDecimal(), pagado.GetProperty("cubiertoConCredito").GetBoolean(),
            pagado.GetProperty("causa").GetProperty("tipo").GetString(), pagado.GetProperty("causa").GetProperty("id").GetString(), pagado.GetProperty("causa").GetProperty("importe").GetDecimal(),
            pagado.GetProperty("version").GetInt32()));
        Assert.Equal(1, await e.ContarAsync("ven_documento", "importe_pagado = 300 AND saldo_por_pagar = 0 AND version = 4"));
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/ven/documentos?pendienteDeCobro=true", t.Admin)).Cuerpo.GetProperty("total").GetInt32());

        // Un cobro no mueve inventario (regla dura 10) y el identificador de un pago no sirve para anotar un reembolso (SPEC-VEN-003): el documento no cambia.
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        var reversa = await e.EnProcesoAsync(t.Admin, s => s.GetRequiredService<IPagosDeDocumento>().RevertirAsync(documento, pagoUno, 1m, CancellationToken.None));
        Assert.Equal("core.datos_invalidos", reversa.Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("ven_documento", "importe_pagado = 300 AND saldo_por_pagar = 0 AND version = 4"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IPagosDeDocumento_rechaza_un_documento_cancelado_o_a_credito_y_un_pagoId_de_otra_sucursal_sin_revelar_nada()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, conFinanzas: true);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "PAG-2", 100m, existencia: 20m);
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio de Pagos");
        await e.EjecutarAsync(CreditoDePrueba.Tablas);
        await e.EjecutarAsync($"INSERT INTO prueba_fin_linea (tercero_id, limite, saldo) VALUES (UUID_TO_BIN('{cliente}'), 5000, 0)");
        var (contado, aCredito, cancelado) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        Assert.Equal(HttpStatusCode.Created, (await e.VenderAsync(t.Admin, contado.ToString(), [new(producto, 1m)], 100m)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await e.VenderAsync(t.Admin, aCredito.ToString(), [new(producto, 1m)], 100m, cliente, aCredito: true)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await e.VenderAsync(t.Admin, cancelado.ToString(), [new(producto, 1m)], 100m)).Estado);
        await e.EjecutarAsync($"UPDATE ven_documento SET estado = 'cancelado' WHERE id = UUID_TO_BIN('{cancelado}')");
        Task<Plataforma.Compartido.Resultado<PagoAplicado>> Aplicar(Guid documento, Guid pago, decimal importe) =>
            e.EnProcesoAsync(t.Admin, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(documento, pago, importe, CancellationToken.None));

        Assert.Equal("ven.documento.cancelado", (await Aplicar(cancelado, Guid.CreateVersion7(), 10m)).Error!.Codigo);
        var credito = await Aplicar(aCredito, Guid.CreateVersion7(), 10m);
        Assert.Equal("ven.documento.sin_saldo", credito.Error!.Codigo);
        Assert.Equal(0, await e.ContarAsync("ven_documento_pago_aplicado"));

        // Un pagoId que ya existe en otra empresa (la llave es única en toda la base): el error del contrato y nada del otro documento.
        var ajeno = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO ven_documento_pago_aplicado (id, empresa_id, sucursal_id, documento_id, tipo, importe, saldo_resultante, pagado_resultante, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{Guid.CreateVersion7()}'), UUID_TO_BIN('{Guid.CreateVersion7()}'), 'pago', 7, 1, 1, UTC_TIMESTAMP(3)); SET FOREIGN_KEY_CHECKS = 1");
        var repetido = await Aplicar(contado, ajeno, 10m);
        Assert.Equal("core.datos_invalidos", repetido.Error!.Codigo);
        Assert.Equal("pagoId", repetido.Error.Detalle![0].Campo);
        Assert.DoesNotContain("7", repetido.Error.Mensaje, StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{contado}') AND importe_pagado = 0 AND saldo_por_pagar = 100"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IConfirmacionVentas_con_lo_que_POS_ya_valido_devuelve_el_cambio_y_exige_que_lo_pagado_cubra_el_total()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "POS-1", 100m, existencia: 20m);
        var turno = Guid.CreateVersion7();
        Task<Plataforma.Compartido.Resultado<VentaConfirmada>> Confirmar(Guid doc, decimal pagado, decimal efectivo, bool aCredito = false, decimal cantidad = 1m, decimal total = 100m) =>
            e.EnProcesoAsync(t.Admin, s => s.GetRequiredService<IConfirmacionVentas>().ConfirmarAsync(
                new ConfirmarVentaComando(doc, null, null, [new LineaDeVenta(Guid.CreateVersion7(), Guid.Parse(producto), cantidad, null, null, null, null, null)], total, aCredito, null, null, null, pagado, efectivo, turno),
                CancellationToken.None));

        var falta = await Confirmar(Guid.CreateVersion7(), 99.99m, 99.99m);
        var cambioSinEfectivo = await Confirmar(Guid.CreateVersion7(), 150m, 20m);
        var creditoAlPublico = await Confirmar(Guid.CreateVersion7(), 0m, 0m, aCredito: true);
        var conCambio = await Confirmar(Guid.CreateVersion7(), 500m, 500m, cantidad: 3.5m, total: 350m);

        Assert.Equal("ven.documento.pagos_distintos_del_total", falta.Error!.Codigo);
        Assert.Equal("ven.documento.cambio_mayor_al_efectivo", cambioSinEfectivo.Error!.Codigo);
        Assert.Equal("ven.credito.cliente_no_identificado", creditoAlPublico.Error!.Codigo); // con FIN cargado, el público en general no compra a crédito (SPEC-VEN-001 §5.1)
        Assert.True(conCambio.EsCorrecto, conCambio.Error?.Mensaje);
        Assert.Equal((350m, 350m, 150m, 350m, "S1V-000001"), (conCambio.Valor.Total, conCambio.Valor.ImportePagado, conCambio.Valor.Cambio, conCambio.Valor.SaldoPorPagar, conCambio.Valor.Folio));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"turno_id = UUID_TO_BIN('{turno}') AND importe_pagado = 0 AND saldo_por_pagar = 350"));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
        Assert.Equal(16.5m, await e.ExistenciaAsync(producto, t.Almacen));
        Assert.Equal(2L, await e.FolioSiguienteAsync());

        // Fuera de una transacción el contrato no trabaja: nunca abre una propia (ADR-005).
        await using var alcance = e.Servicios.CreateAsyncScope();
        _ = await alcance.ServiceProvider.GetRequiredService<Plataforma.Core.Aplicacion.ValidarSesion>().EjecutarAsync(t.Admin, CancellationToken.None);
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => alcance.ServiceProvider.GetRequiredService<IConfirmacionVentas>().ConfirmarAsync(
            new ConfirmarVentaComando(Guid.CreateVersion7(), null, null, [], 0m, false, null, null, null, 0m, 0m, null), CancellationToken.None));
    }
}
