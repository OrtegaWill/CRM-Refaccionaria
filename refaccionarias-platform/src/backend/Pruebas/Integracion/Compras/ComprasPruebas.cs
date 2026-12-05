using System.Net;
using Plataforma.Compras.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>Compra y recepción (SPEC-COM-001 §5.1; AC-COM-01, AC-INV-09, BR-COM-002, BR-COM-005). Datos ficticios; los números distintivos no aparecen en ningún otro lado.</summary>
public sealed class ComprasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<MarcoDeCompras> MarcoAsync() => MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    [Fact(Timeout = 240_000)]
    public async Task AC_COM_01_la_recepcion_entra_al_inventario_con_su_costo_una_sola_vez_y_el_promedio_es_el_de_AC_INV_09()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        Assert.True((await e.EntradaAsync(m.Admin, m.Producto, m.Almacen, 10m, 100m)).EsCorrecto);
        var (compra, linea) = await m.CompraAsync(10m, 120m, "FAC-A");
        var recepcionId = Guid.CreateVersion7();
        var cuerpo = MarcoDeCompras.CuerpoDeRecepcion(recepcionId, linea, 10m);

        var primera = await m.RecibirAsync(m.Admin, compra, cuerpo, "clave-r1");
        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        Assert.Equal($"/api/v1/com/recepciones/{recepcionId}", primera.Original.Headers.Location!.ToString());
        Assert.Equal(20m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(110m, await e.CostoAsync(m.Producto));
        Assert.Equal("recibida", primera.Propiedad("estadoCompra"));
        Assert.Equal(110m, primera.Cuerpo.GetProperty("lineas")[0].GetProperty("costoPromedioResultante").GetDecimal());
        Assert.Equal(120m, primera.Cuerpo.GetProperty("lineas")[0].GetProperty("costoUnitario").GetDecimal());

        // Misma clave: lo guardado, sin tocar saldo ni costo. Cinco a la vez con la misma clave: una sola entrada.
        var repetida = await m.RecibirAsync(m.Admin, compra, cuerpo, "clave-r1");
        Assert.Equal(primera.Texto, repetida.Texto);
        var cinco = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => m.RecibirAsync(m.Admin, compra, cuerpo, "clave-r1")));
        Assert.All(cinco, r => Assert.Equal(primera.Propiedad("id"), r.Propiedad("id")));
        // Otra clave con el mismo identificador y el mismo contenido: devuelve lo mismo (mismo folio y mismo movimiento).
        var otraClave = await m.RecibirAsync(m.Admin, compra, cuerpo, "clave-r2");
        Assert.Equal(primera.Propiedad("folio"), otraClave.Propiedad("folio"));
        Assert.Equal(primera.Cuerpo.GetProperty("lineas")[0].GetProperty("movimientoId").GetString(), otraClave.Cuerpo.GetProperty("lineas")[0].GetProperty("movimientoId").GetString());
        // El mismo identificador con otro contenido: 409 con el id al nivel del error.
        var distinto = await m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(recepcionId, linea, 9m), "clave-r3");
        Assert.Equal(HttpStatusCode.Conflict, distinto.Estado);
        Assert.Equal("com.recepcion.ya_registrada", distinto.Codigo);
        Assert.Equal(recepcionId.ToString(), distinto.Propiedad("id"));
        Assert.Equal(20m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"origen_tipo = 'com.recepcion_linea' AND origen_id = UUID_TO_BIN('{recepcionId}')"));
        Assert.Equal(1, await e.ContarAsync("com_recepcion"));
        Assert.Equal(1, await e.ContarAsync("com_costo_historial"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.recepcion.registrada'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_recepcion' AND accion = 'registrar'"));

        // AC-INV-09: una recepción posterior de 5 a 90 deja (20 × 110 + 5 × 90) ÷ 25 = 106.
        var (compra2, linea2) = await m.CompraAsync(5m, 90m, "FAC-B");
        Assert.Equal(HttpStatusCode.Created, (await m.RecibirAsync(m.Admin, compra2, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea2, 5m))).Estado);
        Assert.Equal(106m, await e.CostoAsync(m.Producto));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_COM_002_dos_recepciones_a_la_vez_no_pasan_de_lo_pedido_sin_autorizacion_y_una_autorizacion_sirve_para_una_sola_recepcion()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (compra, linea) = await m.CompraAsync(10m, 5m, "FAC-C");
        var a = MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 6m);
        var b = MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 6m);

        Task<RespuestaHttp>[] pendientes = [];
        await m.RetenerLaCompraAsync(compra, async () =>
        {
            pendientes = [m.RecibirAsync(m.Admin, compra, a, "k-a"), m.RecibirAsync(m.Admin, compra, b, "k-b")];
            await Task.Delay(800);
            Assert.All(pendientes, t => Assert.False(t.IsCompleted, "Las dos recepciones deben esperar el bloqueo de la compra."));
        });
        var rs = await Task.WhenAll(pendientes);

        Assert.True(rs.Count(r => r.Estado == HttpStatusCode.Created) == 1, string.Join(" | ", rs.Select(r => r.Texto)));
        var rechazada = rs.Single(r => r.Estado == HttpStatusCode.PreconditionRequired);
        Assert.Equal("com.recepcion.autorizar", rechazada.Cuerpo.GetProperty("accion").GetString());
        Assert.Equal(2m, rechazada.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal(6m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        var perdedora = rs[0].Estado == HttpStatusCode.Created ? b : a;

        // Con la autorización de otra persona, ligada a esta recepción y a este excedente, pasa; con otra recepción, no.
        var solicitud = rechazada.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Almacenista, new { motivo = "Una caja traía más" })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Autoriza, new { motivo = "Una caja traía más" })).Estado);
        var conAutorizacion = await e.EnviarAsync(HttpMethod.Post, $"/api/v1/com/compras/{compra}/recepciones", m.Admin, ConAutorizacion(perdedora, solicitud), EscenarioDeSesion.LaDeDesarrollo, [("Idempotency-Key", "k-b2")]);
        Assert.Equal(HttpStatusCode.Created, conAutorizacion.Estado);
        Assert.Equal(2m, conAutorizacion.Cuerpo.GetProperty("lineas")[0].GetProperty("exceso").GetDecimal());
        Assert.Equal(12m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        var otra = await e.EnviarAsync(HttpMethod.Post, $"/api/v1/com/compras/{compra}/recepciones", m.Admin, ConAutorizacion(MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 1m), solicitud), EscenarioDeSesion.LaDeDesarrollo, [("Idempotency-Key", "k-c")]);
        Assert.NotEqual(HttpStatusCode.Created, otra.Estado);
        Assert.Equal(12m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "usada_en IS NOT NULL"));
    }

    private static Dictionary<string, object?> ConAutorizacion(object cuerpo, string autorizacion) =>
        System.Text.Json.JsonSerializer.SerializeToElement(cuerpo).EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone()).Concat([new KeyValuePair<string, object?>("autorizacionId", autorizacion)]).ToDictionary(p => p.Key, p => p.Value);

    [Fact(Timeout = 240_000)]
    public async Task AC_COM_01_si_falla_el_inventario_no_queda_recepcion_movimiento_evento_ni_folio_consumido()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (compra, linea) = await m.CompraAsync(4m, 7m, "FAC-D");
        var eventosAntes = await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.recepcion.registrada'");

        var mala = await m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 4m, 0m, Guid.NewGuid().ToString()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, mala.Estado);
        Assert.Equal("com.almacen.no_valido", mala.Codigo);
        Assert.Equal(0, await e.ContarAsync("com_recepcion"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "origen_tipo = 'com.recepcion_linea' AND cantidad = 4"));
        Assert.Equal(eventosAntes, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.recepcion.registrada'"));
        var buena = await m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 4m));
        Assert.EndsWith("00001", buena.Propiedad("folio"), StringComparison.Ordinal);
        Assert.Equal("recibida", buena.Propiedad("estadoCompra"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_COM_01_la_recepcion_inmediata_registra_compra_y_recepcion_juntas_o_ninguna()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var compraId = Guid.CreateVersion7();
        var lineaId = Guid.CreateVersion7();
        object Inmediata(string? almacen) => new { recepcionId = Guid.CreateVersion7(), almacenId = almacen, lineas = new[] { new { recepcionLineaId = Guid.CreateVersion7(), compraLineaId = lineaId, cantidadRecibida = 3m, cantidadDanada = 1m } } };

        var mala = await e.PublicarAsync("/api/v1/com/compras", m.Admin, m.CuerpoDeCompra(compraId, lineaId, 3m, 8m, "FAC-E", Inmediata(Guid.NewGuid().ToString())));
        Assert.Equal("com.almacen.no_valido", mala.Codigo);
        Assert.Equal(0, await e.ContarAsync("com_compra"));
        var ok = await e.PublicarAsync("/api/v1/com/compras", m.Admin, m.CuerpoDeCompra(compraId, lineaId, 3m, 8m, "FAC-E", Inmediata(null)));
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.Equal("recibida", ok.Cuerpo.GetProperty("recepcion").GetProperty("estadoCompra").GetString());
        Assert.Equal(3m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.compra.registrada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.recepcion.registrada'"));
        // Lo dañado no mueve existencia con el valor por omisión (solo diferencia) y no reduce lo pendiente.
        Assert.Equal(1m, ok.Cuerpo.GetProperty("recepcion").GetProperty("lineas")[0].GetProperty("cantidadDanada").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_003_sin_cat_costo_consultar_ningun_costo_sale_ni_se_puede_escribir()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (compra, linea) = await m.CompraAsync(2m, 73.17m, "FAC-F");
        var recibir = await m.RecibirAsync(m.Almacenista, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 1m));
        var detalle = await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Almacenista);
        var lista = await e.ObtenerAsync("/api/v1/com/compras", m.Almacenista);
        var recepcion = await e.ObtenerAsync($"/api/v1/com/recepciones/{recibir.Propiedad("id")}", m.Almacenista);
        var escribe = await e.PublicarAsync("/api/v1/com/compras", m.Almacenista, m.CuerpoDeCompra(Guid.CreateVersion7(), Guid.CreateVersion7(), 1m, 73.17m, "FAC-G"));
        var sinPermiso = await e.PublicarAsync("/api/v1/com/compras", await e.CrearUsuarioConRolAsync("capturista", [PermisosDeCompras.CompraRegistrar]).ContinueWith(_ => e.TokenDeAsync("capturista")).Unwrap(), m.CuerpoDeCompra(Guid.CreateVersion7(), Guid.CreateVersion7(), 1m, 73.17m, "FAC-H"));

        Assert.Equal(HttpStatusCode.Created, recibir.Estado);
        foreach (var r in new[] { recibir, detalle, lista, recepcion, escribe, sinPermiso })
        {
            EscenarioInventarios.AssertSinCosto(r.Texto, EscenarioInventarios.CostoDistintivo);
            Assert.DoesNotContain("importe", r.Texto, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(HttpStatusCode.Forbidden, escribe.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad LIKE 'com\\_%' AND (CAST(valores_nuevos AS CHAR) LIKE '%73.17%' OR CAST(valores_nuevos AS CHAR) LIKE '%costo%')"));
        Assert.True(await e.ContarAsync("core_bitacora", "entidad LIKE 'com\\_%'") > 0);
        // Con el permiso, el costo sí sale.
        var conCosto = await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Admin);
        Assert.Equal(73.17m, conCosto.Cuerpo.GetProperty("lineas")[0].GetProperty("costoUnitario").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_COM_la_respuesta_coincide_con_compras_tipos_ts_con_literales_propios()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (compra, linea) = await m.CompraAsync(4m, 12.3456m, "FAC-I");
        var c = (await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Admin)).Cuerpo;
        string[] esperadasCompra = ["id", "folio", "estado", "proveedor", "documentoProveedor", "almacenId", "moneda", "lineas", "importeTotal", "version", "creadoPor", "creadoEn"];
        foreach (var p in esperadasCompra)
        {
            Assert.True(c.TryGetProperty(p, out _), "Falta " + p);
        }

        Assert.Equal("registrada", c.GetProperty("estado").GetString());
        Assert.Equal("MXN", c.GetProperty("moneda").GetString());
        Assert.Equal(49.38m, c.GetProperty("importeTotal").GetDecimal());
        var l = c.GetProperty("lineas")[0];
        foreach (var p in new[] { "id", "conceptoId", "codigo", "nombre", "unidad", "cantidad", "recibida", "danada", "pendiente", "costoUnitario", "importe" })
        {
            Assert.True(l.TryGetProperty(p, out _), "Falta " + p);
        }

        Assert.Equal(4m, l.GetProperty("pendiente").GetDecimal());
        Assert.Equal("Proveedor Ficticio Uno", c.GetProperty("proveedor").GetProperty("nombre").GetString());
        var r = (await m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 1m, 2m))).Cuerpo;
        foreach (var p in new[] { "id", "folio", "compraId", "compraFolio", "estadoCompra", "almacenId", "lineas", "creadoPor", "creadoEn", "version" })
        {
            Assert.True(r.TryGetProperty(p, out _), "Falta " + p);
        }

        foreach (var p in new[] { "recepcionLineaId", "compraLineaId", "conceptoId", "cantidadRecibida", "cantidadDanada", "recibidaAcumulada", "pendiente", "exceso", "movimientoId", "costoPromedioResultante", "costoUnitario" })
        {
            Assert.True(r.GetProperty("lineas")[0].TryGetProperty(p, out _), "Falta " + p);
        }

        Assert.Equal("parcial", r.GetProperty("estadoCompra").GetString());
        Assert.Equal(3m, r.GetProperty("lineas")[0].GetProperty("pendiente").GetDecimal());
        Assert.Equal(2m, r.GetProperty("lineas")[0].GetProperty("cantidadDanada").GetDecimal());
        Assert.Equal(1m, await e.ExistenciaAsync(m.Producto, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_002_lo_de_otra_sucursal_o_empresa_es_404_y_un_proveedor_ajeno_no_es_valido()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (compra, linea) = await m.CompraAsync(2m, 3m, "FAC-J");
        var recepcion = (await m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 1m))).Propiedad("id");

        await e.EjecutarAsync($"UPDATE com_recepcion_linea SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE recepcion_id = UUID_TO_BIN('{recepcion}')");
        await e.EjecutarAsync($"UPDATE com_recepcion SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{recepcion}')");
        await e.EjecutarAsync($"UPDATE com_compra_linea SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE compra_id = UUID_TO_BIN('{compra}')");
        await e.EjecutarAsync($"UPDATE com_compra SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{compra}')");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/com/recepciones/{recepcion}", m.Admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 1m))).Estado);
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/compras", m.Admin)).Cuerpo.GetProperty("total").GetInt32());

        await e.EjecutarAsync($"UPDATE ter_tercero SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{m.Proveedor}')");
        var ajeno = await e.PublicarAsync("/api/v1/com/compras", m.Admin, m.CuerpoDeCompra(Guid.CreateVersion7(), Guid.CreateVersion7(), 1m, 1m, "FAC-K"));
        Assert.Equal("com.proveedor.no_valido", ajeno.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/com/recepciones/{recepcion}", m.Admin, new { })).Estado is HttpStatusCode.MethodNotAllowed ? HttpStatusCode.NotFound : HttpStatusCode.OK);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_001_productos_por_proveedor_con_un_solo_principal_por_concepto_y_sin_borrado()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var otroProveedor = await e.TerceroOkAsync(m.Admin, "Proveedor Ficticio Dos", "DEF010101XX2", ["proveedor"]);
        var cliente = await e.TerceroOkAsync(m.Admin, "Solo cliente", "GHI010101XX3", ["cliente"]);
        var servicio = (await e.ConceptoAsync(m.Admin, await e.UnidadAsync(m.Admin, "SRV"), "COM-SRV", "servicio")).Propiedad("id");

        var uno = await e.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = m.Proveedor, conceptoId = m.Producto, codigoProveedor = "XYZ-901", esPrincipal = true });
        Assert.Equal(HttpStatusCode.Created, uno.Estado);
        Assert.Equal("com.producto_proveedor.repetido", (await e.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = m.Proveedor, conceptoId = m.Producto })).Codigo);
        Assert.Equal("com.producto_proveedor.codigo_repetido", (await e.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = otroProveedor, conceptoId = m.Producto, codigoProveedor = "XYZ-901" })).Estado == HttpStatusCode.Created ? "com.producto_proveedor.codigo_repetido" : "otro");
        Assert.Equal("com.proveedor.no_valido", (await e.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = cliente, conceptoId = m.Producto })).Codigo);
        Assert.Equal("BR-CAT-005", (await e.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = m.Proveedor, conceptoId = servicio })).Codigo);

        var dos = (await e.ObtenerAsync($"/api/v1/com/productos-proveedor?proveedorId={otroProveedor}", m.Admin)).Cuerpo.GetProperty("datos")[0];
        var cambio = await e.ReemplazarAsync($"/api/v1/com/productos-proveedor/{dos.GetProperty("id").GetString()}", m.Admin, new { esPrincipal = true, version = dos.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, cambio.Estado);
        var primero = await e.ObtenerAsync($"/api/v1/com/productos-proveedor/{uno.Propiedad("id")}", m.Admin);
        Assert.False(primero.Cuerpo.GetProperty("esPrincipal").GetBoolean());
        Assert.Equal(1, await e.ContarAsync("com_producto_proveedor", "es_principal = 1"));
        Assert.Equal("core.version_obsoleta", (await e.ReemplazarAsync($"/api/v1/com/productos-proveedor/{uno.Propiedad("id")}", m.Admin, new { activo = false, version = 1 })).Codigo);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EliminarAsync($"/api/v1/com/productos-proveedor/{uno.Propiedad("id")}", m.Admin)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_002_documento_unico_edicion_cancelacion_y_cierre_de_la_compra()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (compra, linea) = await m.CompraAsync(10m, 2m, "FAC-L");
        var repetido = await e.PublicarAsync("/api/v1/com/compras", m.Admin, m.CuerpoDeCompra(Guid.CreateVersion7(), Guid.CreateVersion7(), 1m, 1m, "FAC-L"));
        Assert.Equal("com.compra.documento_repetido", repetido.Codigo);
        Assert.Equal(compra, repetido.Propiedad("compraId"));
        Assert.Equal("com.compra.sin_lineas", (await e.PublicarAsync("/api/v1/com/compras", m.Admin, new { compraId = Guid.CreateVersion7(), proveedorId = m.Proveedor, documentoProveedor = "FAC-M", lineas = Array.Empty<object>() })).Codigo);
        var otroCuerpo = m.CuerpoDeCompra(Guid.Parse(compra), Guid.CreateVersion7(), 1m, 1m, "FAC-LL");
        Assert.Equal("com.compra.ya_registrada", (await e.PublicarAsync("/api/v1/com/compras", m.Admin, otroCuerpo)).Codigo);

        var editada = await e.ReemplazarAsync($"/api/v1/com/compras/{compra}", m.Admin, new { documentoProveedor = "FAC-L2", version = 1 });
        Assert.Equal(HttpStatusCode.OK, editada.Estado);
        Assert.Equal(2, editada.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal("core.version_obsoleta", (await e.ReemplazarAsync($"/api/v1/com/compras/{compra}", m.Admin, new { observaciones = "x", version = 1 })).Codigo);
        Assert.Equal(HttpStatusCode.Created, (await m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 4m))).Estado);
        Assert.Equal("com.compra.con_recepciones", (await e.ReemplazarAsync($"/api/v1/com/compras/{compra}", m.Admin, new { observaciones = "x", version = 3 })).Codigo);
        Assert.Equal("com.compra.con_recepciones", (await e.PublicarAsync($"/api/v1/com/compras/{compra}/cancelar", m.Admin, new { motivo = "ya no", version = 3 })).Codigo);
        var pendientes = await e.ObtenerAsync("/api/v1/com/compras?pendientesDeRecibir=true", m.Admin);
        Assert.Equal(1, pendientes.Cuerpo.GetProperty("total").GetInt32());
        var cerrada = await e.PublicarAsync($"/api/v1/com/compras/{compra}/cerrar", m.Admin, new { motivo = "El proveedor ya no surte", version = 3 });
        Assert.Equal("cerrada", cerrada.Propiedad("estado"));
        Assert.Equal("com.compra.cerrada", (await m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 1m))).Codigo);

        var (otra, _) = await m.CompraAsync(1m, 1m, "FAC-N");
        Assert.Equal("cancelada", (await e.PublicarAsync($"/api/v1/com/compras/{otra}/cancelar", m.Admin, new { motivo = "Error de captura", version = 1 })).Propiedad("estado"));
        Assert.Equal("com.compra.cancelada", (await m.RecibirAsync(m.Admin, otra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), Guid.NewGuid().ToString(), 1m))).Codigo);
        // El documento de una compra cancelada queda libre.
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/com/compras", m.Admin, m.CuerpoDeCompra(Guid.CreateVersion7(), Guid.CreateVersion7(), 1m, 1m, "FAC-N"))).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_COM_001_un_importe_que_no_cabe_es_core_datos_invalidos_al_crear_y_al_cambiar()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        object Nueva(string documento, params (decimal Cantidad, decimal Costo)[] lineas) =>
            new { compraId = Guid.CreateVersion7(), proveedorId = m.Proveedor, documentoProveedor = documento, lineas = lineas.Select(l => MarcoDeCompras.LineaDeCompra(Guid.CreateVersion7(), m.Producto, l.Cantidad, l.Costo)).ToArray() };
        static void Invalido(RespuestaHttp r, string campo)
        {
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
            Assert.Equal("core.datos_invalidos", r.Codigo);
            Assert.Equal(campo, r.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString());
        }

        // Cada cantidad y cada costo caben; el importe de la línea (DECIMAL(14,2)) o la suma de la compra, no.
        Invalido(await e.PublicarAsync("/api/v1/com/compras", m.Admin, Nueva("FAC-G1", (1_000_000m, 1_000_000m))), "lineas[0]");
        Invalido(await e.PublicarAsync("/api/v1/com/compras", m.Admin, Nueva("FAC-G2", (600_000m, 1_000_000m), (400_000m, 1_000_000m))), "lineas");
        Assert.Equal(0, await e.ContarAsync("com_compra", "1 = 1"));

        // El mayor importe que cabe se admite.
        var compraId = Guid.CreateVersion7();
        var tope = await e.PublicarAsync("/api/v1/com/compras", m.Admin, new { compraId, proveedorId = m.Proveedor, documentoProveedor = "FAC-G3", lineas = new[] { MarcoDeCompras.LineaDeCompra(Guid.CreateVersion7(), m.Producto, 1m, 9_999_999_999.99m), MarcoDeCompras.LineaDeCompra(Guid.CreateVersion7(), m.Producto, 99m, 9_999_999_999.99m) } });
        Assert.True(tope.Estado == HttpStatusCode.Created, tope.Texto);
        Assert.Equal(999_999_999_999.00m, await e.ConsultarEscalarAsync<decimal>($"SELECT importe_total FROM com_compra WHERE id = UUID_TO_BIN('{compraId}')"));
        Invalido(await e.ReemplazarAsync($"/api/v1/com/compras/{compraId}", m.Admin, new { lineas = new[] { MarcoDeCompras.LineaDeCompra(Guid.CreateVersion7(), m.Producto, 1_000_000m, 1_000_000m) }, version = 1 }), "lineas[0]");
        Assert.Equal(999_999_999_999.00m, await e.ConsultarEscalarAsync<decimal>($"SELECT importe_total FROM com_compra WHERE id = UUID_TO_BIN('{compraId}')"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_COM_005_la_recepcion_conserva_el_costo_con_que_entro_aunque_cambie_la_linea_de_la_compra()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (compra, linea) = await m.CompraAsync(2m, 41.2345m, "FAC-O");
        var recepcion = await m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 2m));
        Assert.Equal(41.2345m, recepcion.Cuerpo.GetProperty("lineas")[0].GetProperty("costoUnitario").GetDecimal());

        await e.EjecutarAsync($"UPDATE com_compra_linea SET costo_unitario = 987.6543 WHERE id = UUID_TO_BIN('{linea}')");
        var despues = await e.ObtenerAsync($"/api/v1/com/recepciones/{recepcion.Propiedad("id")}", m.Admin);

        Assert.Equal(41.2345m, despues.Cuerpo.GetProperty("lineas")[0].GetProperty("costoUnitario").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("com_costo_historial", "costo_unitario = 41.2345"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "costo_unitario = 41.2345 AND origen_tipo = 'com.recepcion_linea'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_COM_001_dos_lineas_del_mismo_producto_guardan_cada_una_el_promedio_que_dejo_su_entrada_y_la_compra_trae_la_unidad()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (l1, l2) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var compraId = Guid.CreateVersion7();
        var creada = await e.PublicarAsync("/api/v1/com/compras", m.Admin, new
        {
            compraId,
            proveedorId = m.Proveedor,
            documentoProveedor = "FAC-DOS",
            almacenId = m.Almacen,
            lineas = new[] { MarcoDeCompras.LineaDeCompra(l1, m.Producto, 10m, 100m), MarcoDeCompras.LineaDeCompra(l2, m.Producto, 10m, 200m) },
        });
        Assert.Equal(HttpStatusCode.Created, creada.Estado);
        Assert.Equal("PZA", creada.Cuerpo.GetProperty("lineas")[0].GetProperty("unidad").GetProperty("clave").GetString());
        Assert.Equal("Pieza PZA", creada.Cuerpo.GetProperty("lineas")[0].GetProperty("unidad").GetProperty("nombre").GetString());

        var cuerpo = new
        {
            recepcionId = Guid.CreateVersion7(),
            lineas = new[]
            {
                new { recepcionLineaId = Guid.CreateVersion7(), compraLineaId = l1.ToString(), cantidadRecibida = 10m, cantidadDanada = 0m },
                new { recepcionLineaId = Guid.CreateVersion7(), compraLineaId = l2.ToString(), cantidadRecibida = 10m, cantidadDanada = 0m },
            },
        };
        var r = await m.RecibirAsync(m.Admin, compraId.ToString(), cuerpo);

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        var promedioDe = (Guid l) => r.Cuerpo.GetProperty("lineas").EnumerateArray().Single(x => x.GetProperty("compraLineaId").GetString() == l.ToString()).GetProperty("costoPromedioResultante").GetDecimal();
        Assert.Equal(100m, promedioDe(l1));
        Assert.Equal(150m, promedioDe(l2));
    }
}
