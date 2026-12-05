using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Verificacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// Corrección de una recepción, devolución a proveedor, historial de costo y costo promedio (SPEC-COM-001 §5.1; BR-COM-003, BR-INV-001; AC-COM-04). Datos ficticios; los costos distintivos no aparecen en otro lado.
/// </summary>
public sealed class CorreccionesYDevolucionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<MarcoDeCompras> MarcoAsync() => MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    [Fact(Timeout = 240_000)]
    public async Task BR_COM_motivo_de_otro_tipo_se_rechaza_en_la_correccion_y_en_la_devolucion()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.RecibidaAsync(10m, 100m, "FAC-M1");
        var version = await m.VersionDeCompraAsync(r.Compra);

        var correccion = await m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(Guid.CreateVersion7(), r.RecepcionLinea, 6m, 0m, version, motivo: m.MotivoDeOtroTipo));
        Assert.Equal("core.datos_invalidos", correccion.Codigo);
        Assert.Contains("correccionRecepcion", correccion.Texto, StringComparison.Ordinal);
        var cruzada = await m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(Guid.CreateVersion7(), r.RecepcionLinea, 6m, 0m, version, motivo: m.Motivo));
        Assert.Equal("core.datos_invalidos", cruzada.Codigo);

        var devolucion = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 1m, m.MotivoDeOtroTipo));
        Assert.Equal("core.datos_invalidos", devolucion.Codigo);
        Assert.Contains("devolucionProveedor", devolucion.Texto, StringComparison.Ordinal);
        var devolucionCruzada = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 1m, m.MotivoDeCorreccion));
        Assert.Equal("core.datos_invalidos", devolucionCruzada.Codigo);
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_COM_04_corregir_no_edita_la_recepcion_compensa_en_inventario_y_exige_la_autorizacion_de_la_correccion()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.RecibidaAsync(10m, 100m, "FAC-C1");
        var correccionId = Guid.CreateVersion7();
        var version = await m.VersionDeCompraAsync(r.Compra);

        // Sin autorización no se corrige: 428 por las piezas corregidas, y no se mueve nada.
        var sin = await m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(correccionId, r.RecepcionLinea, 6m, 0m, version));
        Assert.Equal(HttpStatusCode.PreconditionRequired, sin.Estado);
        Assert.Equal("com.recepcion.autorizar", sin.Cuerpo.GetProperty("accion").GetString());
        Assert.Equal(4m, sin.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("com_recepcion"));

        // Solo hacia menos, nunca por debajo de cero, y con la versión vigente.
        Assert.Equal("core.datos_invalidos", (await m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(Guid.CreateVersion7(), r.RecepcionLinea, 11m, 0m, version))).Codigo);
        Assert.Equal("core.version_obsoleta", (await m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(Guid.CreateVersion7(), r.RecepcionLinea, 6m, 0m, version + 5))).Codigo);

        // La resuelve otra persona con permiso; con ella la corrección pasa.
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{sin.Propiedad("solicitudId")}/aprobar", m.Autoriza, new { motivo = "Se contó mal" })).Estado);
        var cuerpo = m.CuerpoDeCorreccion(correccionId, r.RecepcionLinea, 6m, 0m, version, sin.Propiedad("solicitudId"));
        var ok = await m.CorregirAsync(m.Admin, r.Recepcion, cuerpo, "k-corr");
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.Equal($"/api/v1/com/recepciones/{correccionId}", ok.Original.Headers.Location!.ToString());
        Assert.Equal("correccion", ok.Propiedad("tipo"));
        Assert.Equal(-4m, ok.Cuerpo.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(100m, ok.Cuerpo.GetProperty("lineas")[0].GetProperty("costoUnitario").GetDecimal());
        Assert.Equal(r.RecepcionLinea, ok.Cuerpo.GetProperty("lineas")[0].GetProperty("recepcionLineaOrigenId").GetString());
        Assert.Equal("parcial", ok.Propiedad("estadoCompra"));

        // La recepción original no se editó; la existencia bajó con una salida compensatoria al promedio; el promedio no cambió.
        Assert.Equal(10m, await e.ConsultarEscalarAsync<decimal>($"SELECT cantidad_recibida FROM com_recepcion_linea WHERE id = UUID_TO_BIN('{r.RecepcionLinea}')"));
        Assert.Equal(6m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(100m, await e.CostoAsync(m.Producto));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"origen_tipo = 'com.recepcion_correccion' AND origen_id = UUID_TO_BIN('{correccionId}') AND cantidad = 4 AND sentido = -1 AND compensa_a_id IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("com_costo_historial", "corregido = 1"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.recepcion.corregida'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_recepcion' AND accion = 'corregir'"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "usada_en IS NOT NULL"));

        // Repetir: lo guardado, sin otra salida. Con otro contenido, 409 con el id.
        var repetida = await m.CorregirAsync(m.Admin, r.Recepcion, cuerpo, "k-corr-2");
        Assert.Equal(ok.Propiedad("folio"), repetida.Propiedad("folio"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "origen_tipo = 'com.recepcion_correccion'"));
        var distinto = await m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(correccionId, r.RecepcionLinea, 5m, 0m, version, sin.Propiedad("solicitudId")));
        Assert.Equal(HttpStatusCode.Conflict, distinto.Estado);
        Assert.Equal("com.recepcion.ya_registrada", distinto.Codigo);
        Assert.Equal(correccionId.ToString(), distinto.Propiedad("id"));

        // La autorización de esta corrección no sirve para otra, y una recepción correctiva no se vuelve a corregir.
        var otra = await m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(Guid.CreateVersion7(), r.RecepcionLinea, 5m, 0m, await m.VersionDeCompraAsync(r.Compra), sin.Propiedad("solicitudId")));
        Assert.NotEqual(HttpStatusCode.Created, otra.Estado);
        Assert.Equal("com.recepcion.no_corregible", (await m.CorregirAsync(m.Admin, correccionId.ToString(), m.CuerpoDeCorreccion(Guid.CreateVersion7(), r.RecepcionLinea, 1m, 0m, 1))).Codigo);

        // Sin PUT, PATCH ni DELETE sobre la recepción correctiva.
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.ReemplazarAsync($"/api/v1/com/recepciones/{correccionId}", m.Admin, new { })).Estado);

        // El detalle de la original lista la corrección.
        var detalle = await e.ObtenerAsync($"/api/v1/com/recepciones/{r.Recepcion}", m.Admin);
        Assert.Equal(correccionId.ToString(), detalle.Cuerpo.GetProperty("correcciones")[0].GetProperty("id").GetString());
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_COM_003_no_se_devuelve_mas_de_lo_recibido_menos_lo_corregido_y_devuelto_ni_mas_de_lo_que_hay()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.RecibidaAsync(10m, 100m, "FAC-D1");
        var primera = Guid.CreateVersion7();
        var cuerpoPrimera = MarcoDeCompras.CuerpoDeDevolucion(primera, r.Recepcion, r.RecepcionLinea, 4m, m.Motivo);
        var d1 = await m.DevolverAsync(m.Admin, cuerpoPrimera, "k-d1");
        Assert.Equal(HttpStatusCode.Created, d1.Estado);
        Assert.Equal($"/api/v1/com/devoluciones/{primera}", d1.Original.Headers.Location!.ToString());
        Assert.Equal(6m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(400m, d1.Cuerpo.GetProperty("importeAFavor").GetDecimal());
        Assert.Equal(100m, await e.CostoAsync(m.Producto));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.devolucion.registrada'"));

        // Quien no ve costos devuelve, pero ningún costo ni importe sale.
        var sinCosto = await m.DevolverAsync(m.SinCosto, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 1m, m.Motivo));
        Assert.Equal(HttpStatusCode.Created, sinCosto.Estado);
        EscenarioInventarios.AssertSinCosto(sinCosto.Texto, EscenarioInventarios.CostoDistintivo);
        Assert.DoesNotContain("importe", sinCosto.Texto, StringComparison.OrdinalIgnoreCase);

        // Devuelto 5 de 10: pedir 6 pasa el tope, con lo que dice la línea al nivel del error.
        var exceso = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 6m, m.Motivo));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, exceso.Estado);
        Assert.Equal("BR-COM-003", exceso.Codigo);
        var tope = exceso.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(r.RecepcionLinea, tope.GetProperty("recepcionLineaId").GetString());
        Assert.Equal((10m, 5m, 5m), (tope.GetProperty("recibida").GetDecimal(), tope.GetProperty("devuelta").GetDecimal(), tope.GetProperty("devolvible").GetDecimal()));
        Assert.Equal(5m, await e.ExistenciaAsync(m.Producto, m.Almacen));

        // Corregir por debajo de lo devuelto tampoco: 422 BR-COM-003 antes de pedir autorización.
        var version = await m.VersionDeCompraAsync(r.Compra);
        var bajo = await m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(Guid.CreateVersion7(), r.RecepcionLinea, 4m, 0m, version));
        Assert.Equal("BR-COM-003", bajo.Codigo);
        var corregida = await m.CorregirAutorizadaAsync(r.Recepcion, Guid.CreateVersion7(), r.RecepcionLinea, 7m, 0m);
        Assert.Equal(HttpStatusCode.Created, corregida.Estado);
        Assert.Equal(2m, await e.ExistenciaAsync(m.Producto, m.Almacen));

        // Recibido neto 7, devuelto 5: solo quedan 2 por devolver.
        var tras = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 3m, m.Motivo));
        Assert.Equal("BR-COM-003", tras.Codigo);
        Assert.Equal((7m, 5m, 2m), (tras.Cuerpo.GetProperty("lineas")[0].GetProperty("recibida").GetDecimal(), tras.Cuerpo.GetProperty("lineas")[0].GetProperty("devuelta").GetDecimal(), tras.Cuerpo.GetProperty("lineas")[0].GetProperty("devolvible").GetDecimal()));

        // Lo devolvible pero ya vendido: 422 sin existencia, con el disponible, y sin ofrecer autorización de negativo.
        Assert.True((await e.SalidaAsync(m.Admin, m.Producto, m.Almacen, 2m)).EsCorrecto);
        var sinExistencia = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 1m, m.Motivo));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinExistencia.Estado);
        Assert.Equal("com.devolucion.sin_existencia", sinExistencia.Codigo);
        Assert.Equal(0m, sinExistencia.Cuerpo.GetProperty("disponible").GetDecimal());
        Assert.Equal(r.RecepcionLinea, sinExistencia.Cuerpo.GetProperty("recepcionLineaId").GetString());
        Assert.Equal(0m, await e.ExistenciaAsync(m.Producto, m.Almacen));

        // Una recepción correctiva no se devuelve.
        var correctiva = (await e.ObtenerAsync($"/api/v1/com/recepciones/{r.Recepcion}", m.Admin)).Cuerpo.GetProperty("correcciones")[0].GetProperty("id").GetString()!;
        Assert.Equal("com.devolucion.recepcion_no_valida", (await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), correctiva, r.RecepcionLinea, 1m, m.Motivo))).Codigo);

        // Idempotencia por identificador: el mismo contenido devuelve lo guardado aunque cambie la clave; otro contenido, 409 con el id.
        var repetida = await m.DevolverAsync(m.Admin, cuerpoPrimera, "k-d1-otra");
        Assert.Equal(d1.Propiedad("folio"), repetida.Propiedad("folio"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"origen_tipo = 'com.devolucion_linea' AND origen_id = UUID_TO_BIN('{primera}')"));
        var otro = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(primera, r.Recepcion, r.RecepcionLinea, 2m, m.Motivo), "k-d1-x");
        Assert.Equal(HttpStatusCode.Conflict, otro.Estado);
        Assert.Equal("com.devolucion.ya_registrada", otro.Codigo);
        Assert.Equal(primera.ToString(), otro.Propiedad("id"));

        // Lectura: detalle, lista y el detalle de la recepción con sus correcciones y devoluciones.
        Assert.Equal(d1.Propiedad("folio"), (await e.ObtenerAsync($"/api/v1/com/devoluciones/{primera}", m.Admin)).Propiedad("folio"));
        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/com/devoluciones", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        var detalle = (await e.ObtenerAsync($"/api/v1/com/recepciones/{r.Recepcion}", m.Admin)).Cuerpo;
        Assert.Equal(1, detalle.GetProperty("correcciones").GetArrayLength());
        Assert.Equal(2, detalle.GetProperty("devoluciones").GetArrayLength());

        // IT-298 H1 (SPEC-COM-001 §5.1): la lista de la compra trae lo mismo que el detalle; sin ello no se puede consultar una corrección con la respuesta perdida.
        var lista = (await e.ObtenerAsync($"/api/v1/com/compras/{r.Compra}/recepciones", m.Admin)).Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        var original = lista.Single(x => x.GetProperty("id").GetString() == r.Recepcion);
        Assert.Equal(correctiva, original.GetProperty("correcciones")[0].GetProperty("id").GetString());
        Assert.Equal(2, original.GetProperty("devoluciones").GetArrayLength());
        var deLaCorrectiva = lista.Single(x => x.GetProperty("id").GetString() == correctiva);
        Assert.Equal(0, deLaCorrectiva.GetProperty("correcciones").GetArrayLength());
        Assert.Equal(0, deLaCorrectiva.GetProperty("devoluciones").GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/com/devoluciones", m.Autoriza)).Estado);
        await e.AssertSaldosIgualesALosMovimientosAsync();

        // SPEC-CORE-002 (IT-137): con devoluciones reales COM pasa; devolver más de lo recibido, como lo dejaría una restauración mala, falla.
        await VerificarDatosPruebas.ExigirSanosAsync(m.E.Cadena, ["com"], "pasa  com.devoluciones:", "pasa  com.folios.com_devolucion:", "pasa  com.folios.com_recepcion:", "pasa  com.folios.com_compra:",
            "pasa  com.huerfanas.com_devolucion_linea.devolucion_id:");
        await m.E.EjecutarAsync("UPDATE com_devolucion_linea SET cantidad = cantidad + 1000");
        // Folios que las series volverían a entregar y una línea sin su devolución.
        await m.E.EjecutarAsync("UPDATE core_serie_folio SET siguiente = 1, folios_emitidos = 0 WHERE tipo_documento IN ('com.compra', 'com.recepcion', 'com.devolucion')");
        await VerificarDatosPruebas.ExigirFallasAsync(m.E.Cadena, "com.devoluciones", "com.folios.com_compra", "com.folios.com_recepcion", "com.folios.com_devolucion");
        await m.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; UPDATE com_devolucion_linea SET devolucion_id = UUID_TO_BIN(UUID()); SET FOREIGN_KEY_CHECKS = 1");
        await VerificarDatosPruebas.ExigirFallasAsync(m.E.Cadena, "com.huerfanas.com_devolucion_linea.devolucion_id");
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_COM_003_al_corregir_lo_danado_por_debajo_de_lo_devuelto_el_tope_dice_las_cifras_de_lo_danado()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var dañados = await e.AlmacenAsync(m.Admin, "DAN", "noVendible");
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/core/parametros/com.danados_destino", m.Admin, new { nivel = "sucursal", valor = "noVendible" })).Estado);
        var (compra, linea) = await m.CompraAsync(20m, 100m, "FAC-TD");
        var recepcion = Guid.CreateVersion7();
        var recepcionLinea = Guid.CreateVersion7();
        var recibida = await m.RecibirAsync(m.Admin, compra, new { recepcionId = recepcion, lineas = new[] { new { recepcionLineaId = recepcionLinea, compraLineaId = linea, cantidadRecibida = 10m, cantidadDanada = 5m, almacenDanadosId = dañados } } });
        Assert.True(recibida.Estado == HttpStatusCode.Created, recibida.Texto);
        var devuelta = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), recepcion.ToString(), recepcionLinea.ToString(), 3m, m.Motivo, "danada"));
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);

        var bajo = await m.CorregirAsync(m.Admin, recepcion.ToString(), m.CuerpoDeCorreccion(Guid.CreateVersion7(), recepcionLinea.ToString(), 10m, 1m, await m.VersionDeCompraAsync(compra)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, bajo.Estado);
        Assert.Equal("BR-COM-003", bajo.Codigo);
        var tope = bajo.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((5m, 3m, 2m), (tope.GetProperty("recibida").GetDecimal(), tope.GetProperty("devuelta").GetDecimal(), tope.GetProperty("devolvible").GetDecimal()));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_COM_005_la_devolucion_sale_al_promedio_pero_el_saldo_a_favor_es_al_costo_de_la_recepcion()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        Assert.True((await e.EntradaAsync(m.Admin, m.Producto, m.Almacen, 10m, 100m)).EsCorrecto);
        var r = await m.RecibidaAsync(10m, 120m, "FAC-P1");
        Assert.Equal(110m, await e.CostoAsync(m.Producto));

        var d = await m.DevolverOkAsync(r.Recepcion, r.RecepcionLinea, 5m);
        var linea = d.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(110m, linea.GetProperty("costoUnitario").GetDecimal());
        Assert.Equal(600m, linea.GetProperty("importeAFavor").GetDecimal());
        Assert.Equal(600m, d.Cuerpo.GetProperty("importeAFavor").GetDecimal());
        Assert.Equal(120m, await e.ConsultarEscalarAsync<decimal>("SELECT costo_recepcion FROM com_devolucion_linea"));
        Assert.Equal(110m, await e.CostoAsync(m.Producto));
        Assert.Equal(15m, await e.ExistenciaAsync(m.Producto, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_010_el_historial_de_costo_exige_cat_costo_consultar_se_marca_al_corregir_y_es_de_la_sucursal()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.RecibidaAsync(10m, 77.31m, "FAC-H1");
        var otraCompra = await m.RecibidaAsync(2m, 5m, "FAC-H2");

        var lista = await e.ObtenerAsync("/api/v1/com/costos-historial", m.Admin);
        Assert.Equal(2, lista.Cuerpo.GetProperty("total").GetInt32());
        var primera = lista.Cuerpo.GetProperty("datos")[0];
        Assert.Equal(otraCompra.Recepcion, primera.GetProperty("recepcion").GetProperty("id").GetString());
        Assert.False(primera.GetProperty("corregido").GetBoolean());
        Assert.Equal("COM-1", primera.GetProperty("codigo").GetString());
        Assert.Equal("Proveedor Ficticio Uno", primera.GetProperty("proveedor").GetProperty("nombre").GetString());

        // Sin el permiso de costos, ni el dato ni la ruta: ni quien recibe y devuelve, ni quien autoriza.
        foreach (var token in new[] { m.SinCosto, m.Almacenista, m.Autoriza })
        {
            var sin = await e.ObtenerAsync("/api/v1/com/costos-historial", token);
            Assert.Equal(HttpStatusCode.Forbidden, sin.Estado);
            Assert.DoesNotContain("77.31", sin.Texto, StringComparison.Ordinal);
        }

        // Una corrección marca la fila y no la borra.
        Assert.Equal(HttpStatusCode.Created, (await m.CorregirAutorizadaAsync(r.Recepcion, Guid.CreateVersion7(), r.RecepcionLinea, 8m, 0m)).Estado);
        var marcada = (await e.ObtenerAsync($"/api/v1/com/costos-historial?conceptoId={m.Producto}&proveedorId={m.Proveedor}", m.Admin)).Cuerpo;
        Assert.Equal(2, marcada.GetProperty("total").GetInt32());
        Assert.Equal(1, marcada.GetProperty("datos").EnumerateArray().Count(f => f.GetProperty("corregido").GetBoolean()));
        Assert.Equal(0, (await e.ObtenerAsync($"/api/v1/com/costos-historial?proveedorId={Guid.NewGuid()}", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync("/api/v1/com/costos-historial?desde=ayer", m.Admin)).Estado);

        // Lo de otra sucursal y lo de otra empresa no se ve.
        await e.EjecutarAsync($"UPDATE com_recepcion_linea SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE recepcion_id = UUID_TO_BIN('{otraCompra.Recepcion}')");
        await e.EjecutarAsync($"UPDATE com_recepcion SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{otraCompra.Recepcion}')");
        await e.EjecutarAsync($"UPDATE com_costo_historial SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE recepcion_linea_id IN (SELECT id FROM com_recepcion_linea WHERE recepcion_id = UUID_TO_BIN('{otraCompra.Recepcion}'))");
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/costos-historial", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        await e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0");
        await e.EjecutarAsync($"UPDATE com_costo_historial SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')");
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/costos-historial", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_002_corregir_y_devolver_lo_de_otra_sucursal_o_empresa_es_404()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.RecibidaAsync(5m, 9m, "FAC-I1");
        var devolucion = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(devolucion, r.Recepcion, r.RecepcionLinea, 1m, m.Motivo))).Estado);

        await e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0");
        foreach (var tabla in new[] { "com_devolucion_linea", "com_devolucion", "com_recepcion_linea", "com_recepcion", "com_compra_linea", "com_compra" })
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')");
        }

        Assert.Equal(HttpStatusCode.NotFound, (await m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(Guid.CreateVersion7(), r.RecepcionLinea, 3m, 0m, 1))).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 1m, m.Motivo))).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/com/devoluciones/{devolucion}", m.Admin)).Estado);
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/devoluciones", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(4m, await e.ExistenciaAsync(m.Producto, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_COM_la_correccion_la_devolucion_y_el_historial_coinciden_con_compras_tipos_ts_con_literales_propios()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.RecibidaAsync(10m, 45.5m, "FAC-T1");
        var correccion = await m.CorregirAutorizadaAsync(r.Recepcion, Guid.CreateVersion7(), r.RecepcionLinea, 9m, 0m);
        Assert.Equal(HttpStatusCode.Created, correccion.Estado);
        Assert.Equal(
            ["almacenId", "compraFolio", "compraId", "creadoEn", "creadoPor", "estadoCompra", "folio", "id", "lineas", "tipo", "version"],
            Nombres(correccion.Cuerpo, "observaciones", "correcciones", "devoluciones"));
        Assert.Equal(
            ["cantidadDanada", "cantidadRecibida", "codigo", "compraLineaId", "conceptoId", "costoUnitario", "exceso", "movimientoId", "nombre", "pendiente", "recepcionLineaId", "recepcionLineaOrigenId", "recibidaAcumulada"],
            Nombres(correccion.Cuerpo.GetProperty("lineas")[0], "movimientoDanadosId", "costoPromedioResultante"));

        var d = await m.DevolverOkAsync(r.Recepcion, r.RecepcionLinea, 2m);
        Assert.Equal(["compraId", "creadoEn", "creadoPor", "folio", "id", "importeAFavor", "lineas", "proveedor", "recepcionFolio", "recepcionId"], Nombres(d.Cuerpo));
        Assert.Equal(["cantidad", "costoUnitario", "devolucionLineaId", "importeAFavor", "movimientoId", "recepcionLineaId"], Nombres(d.Cuerpo.GetProperty("lineas")[0]));
        Assert.Equal(["id", "nombre"], Nombres(d.Cuerpo.GetProperty("proveedor")));
        Assert.Equal(91m, d.Cuerpo.GetProperty("importeAFavor").GetDecimal());

        var h = (await e.ObtenerAsync("/api/v1/com/costos-historial", m.Admin)).Cuerpo;
        Assert.Equal(["datos", "pagina", "tamano", "total"], Nombres(h));
        Assert.Equal(["codigo", "conceptoId", "corregido", "costoUnitario", "fecha", "id", "nombre", "proveedor", "recepcion"], Nombres(h.GetProperty("datos")[0]));
        Assert.Equal(["compraId", "folio", "id"], Nombres(h.GetProperty("datos")[0].GetProperty("recepcion")));
        Assert.Equal(45.5m, h.GetProperty("datos")[0].GetProperty("costoUnitario").GetDecimal());

        // 422 BR-COM-003: los literales de las líneas del tope.
        var tope = await m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 50m, m.Motivo));
        Assert.Equal(["devolvible", "devuelta", "recepcionLineaId", "recibida"], Nombres(tope.Cuerpo.GetProperty("lineas")[0]));
    }

    private static string[] Nombres(System.Text.Json.JsonElement elemento, params string[] ignorar) =>
        [.. elemento.EnumerateObject().Select(p => p.Name).Where(n => !ignorar.Contains(n, StringComparer.Ordinal)).Order(StringComparer.Ordinal)];

    [Fact(Timeout = 400_000)]
    public async Task AC_INV_09_el_costo_promedio_coincide_con_un_calculo_independiente_sobre_una_corrida_al_azar_de_recepciones_correcciones_devoluciones_y_salidas()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var azar = new Random(20261202);
        var recepciones = new List<(Recibida R, decimal Costo, decimal Recibida, decimal Devuelta)>();

        // El modelo, escrito aparte de INV: existencia total de la sucursal y promedio.
        decimal existencia = 0m;
        decimal promedio = 0m;
        for (var paso = 0; paso < 36; paso++)
        {
            var candidatas = recepciones.Select((x, i) => (x, i)).Where(t => Math.Min(t.x.Recibida - t.x.Devuelta, existencia) >= 1m).ToList();
            var tipo = paso == 0 || existencia < 1m ? 0 : azar.Next(10);
            if (tipo >= 4 && tipo <= 7 && candidatas.Count == 0)
            {
                tipo = 0;
            }

            if (tipo <= 3)
            {
                var cantidad = azar.Next(1, 21);
                var costo = azar.Next(100, 20001) / 100m;
                var r = await m.RecibidaAsync(cantidad, costo, "AZ-" + paso);
                promedio = existencia <= 0m ? costo : Math.Round(((existencia * promedio) + (cantidad * costo)) / (existencia + cantidad), 4, MidpointRounding.AwayFromZero);
                existencia += cantidad;
                recepciones.Add((r, costo, cantidad, 0m));
            }
            else if (tipo <= 5)
            {
                var (x, i) = candidatas[azar.Next(candidatas.Count)];
                var diferencia = azar.Next(1, (int)Math.Min(x.Recibida - x.Devuelta, existencia) + 1);
                var respuesta = await m.CorregirAutorizadaAsync(x.R.Recepcion, Guid.CreateVersion7(), x.R.RecepcionLinea, x.Recibida - diferencia, 0m);
                Assert.True(respuesta.Estado == HttpStatusCode.Created, respuesta.Texto);
                Assert.Equal(x.Costo, respuesta.Cuerpo.GetProperty("lineas")[0].GetProperty("costoUnitario").GetDecimal());
                existencia -= diferencia;
                recepciones[i] = x with { Recibida = x.Recibida - diferencia };
            }
            else if (tipo <= 7)
            {
                var (x, i) = candidatas[azar.Next(candidatas.Count)];
                var cantidad = azar.Next(1, (int)Math.Min(x.Recibida - x.Devuelta, existencia) + 1);
                var respuesta = await m.DevolverOkAsync(x.R.Recepcion, x.R.RecepcionLinea, cantidad);
                Assert.Equal(Math.Round(cantidad * x.Costo, 2, MidpointRounding.AwayFromZero), respuesta.Cuerpo.GetProperty("importeAFavor").GetDecimal());
                Assert.Equal(promedio, respuesta.Cuerpo.GetProperty("lineas")[0].GetProperty("costoUnitario").GetDecimal());
                existencia -= cantidad;
                recepciones[i] = x with { Devuelta = x.Devuelta + cantidad };
            }
            else
            {
                var cantidad = azar.Next(1, (int)Math.Min(existencia, 5m) + 1);
                Assert.True((await e.SalidaAsync(m.Admin, m.Producto, m.Almacen, cantidad)).EsCorrecto);
                existencia -= cantidad;
            }

            Assert.Equal(existencia, await e.ExistenciaAsync(m.Producto, m.Almacen));
            Assert.Equal(promedio, await e.CostoAsync(m.Producto));
        }

        await e.AssertSaldosIgualesALosMovimientosAsync();
        Assert.True(recepciones.Count > 3);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_COM_003_corregir_y_devolver_la_misma_recepcion_a_la_vez_se_serializan_en_la_compra_y_solo_una_pasa()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.RecibidaAsync(10m, 100m, "FAC-X1");
        var correccionId = Guid.CreateVersion7();
        var version = await m.VersionDeCompraAsync(r.Compra);
        var primera = await m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(correccionId, r.RecepcionLinea, 6m, 0m, version));
        Assert.Equal(HttpStatusCode.PreconditionRequired, primera.Estado);
        _ = await e.PublicarAsync($"/api/v1/core/autorizaciones/{primera.Propiedad("solicitudId")}/aprobar", m.Autoriza, new { motivo = "Error" });

        Task<RespuestaHttp>[] pendientes = [];
        await m.RetenerLaCompraAsync(r.Compra, async () =>
        {
            pendientes =
            [
                m.CorregirAsync(m.Admin, r.Recepcion, m.CuerpoDeCorreccion(correccionId, r.RecepcionLinea, 6m, 0m, version, primera.Propiedad("solicitudId"))),
                m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 7m, m.Motivo)),
            ];
            await Task.Delay(800);
            Assert.All(pendientes, t => Assert.False(t.IsCompleted, "Las dos operaciones deben esperar el bloqueo de la compra."));
        });
        var rs = await Task.WhenAll(pendientes);

        Assert.Equal(1, rs.Count(x => x.Estado == HttpStatusCode.Created));
        var perdedora = rs.Single(x => x.Estado != HttpStatusCode.Created);
        Assert.Equal("BR-COM-003", perdedora.Codigo);
        var gano = rs[0].Estado == HttpStatusCode.Created ? "correccion" : "devolucion";
        Assert.Equal(gano == "correccion" ? 6m : 3m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        Assert.Equal(gano == "correccion" ? 1 : 0, await e.ContarAsync("core_autorizacion", "usada_en IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "origen_tipo IN ('com.recepcion_correccion', 'com.devolucion_linea')"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_INV_006_devolver_mientras_se_vende_la_ultima_pieza_deja_solo_una_salida_y_nunca_existencia_negativa()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.RecibidaAsync(5m, 100m, "FAC-V1");
        Assert.True((await e.SalidaAsync(m.Admin, m.Producto, m.Almacen, 4m)).EsCorrecto);

        Task<RespuestaHttp> devolucion = Task.FromException<RespuestaHttp>(new InvalidOperationException());
        Task<Resultado<IReadOnlyList<Plataforma.Inventarios.Contratos.ResultadoMovimiento>>> venta = Task.FromException<Resultado<IReadOnlyList<Plataforma.Inventarios.Contratos.ResultadoMovimiento>>>(new InvalidOperationException());
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();
            await using (var cmd = new MySqlCommand($"SELECT existencia FROM inv_saldo WHERE concepto_id = UUID_TO_BIN('{m.Producto}') FOR UPDATE", conexion, tx))
            {
                _ = await cmd.ExecuteScalarAsync();
            }

            devolucion = m.DevolverAsync(m.Admin, MarcoDeCompras.CuerpoDeDevolucion(Guid.CreateVersion7(), r.Recepcion, r.RecepcionLinea, 1m, m.Motivo));
            venta = e.SalidaAsync(m.Admin, m.Producto, m.Almacen, 1m);
            await Task.Delay(800);
            Assert.False(devolucion.IsCompleted || venta.IsCompleted, "Las dos salidas deben esperar el bloqueo de INV.");
            await tx.CommitAsync();
        }

        var d = await devolucion;
        var v = await venta;
        Assert.Equal(1, (d.Estado == HttpStatusCode.Created ? 1 : 0) + (v.EsCorrecto ? 1 : 0));
        if (d.Estado != HttpStatusCode.Created)
        {
            Assert.Equal("com.devolucion.sin_existencia", d.Codigo);
        }

        Assert.Equal(0m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task IT_046_el_contrato_de_almacenes_dice_existencia_activo_vendible_y_el_unico_vendible_de_la_sucursal()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var dañados = await e.AlmacenAsync(m.Admin, "DAN", "noVendible");
        var otro = await e.AlmacenAsync(m.Admin, "AJENO");

        async Task<(AlmacenConsultadoPrueba?, Guid?)> PreguntarAsync(string almacen) =>
            (await e.ComoAsync(m.Admin, async s =>
            {
                var c = s.GetRequiredService<Plataforma.Inventarios.Contratos.IAlmacenes>();
                var a = await c.ObtenerAsync(Guid.Parse(almacen), CancellationToken.None);
                return Resultado.Correcto(new Respuesta(a is null ? null : new AlmacenConsultadoPrueba(a.Activo, a.Vendible), await c.UnicoVendibleAsync(CancellationToken.None)));
            })).Valor is { } v ? (v.Almacen, v.Unico) : (null, null);

        Assert.Equal((new AlmacenConsultadoPrueba(true, true), (Guid?)null), await PreguntarAsync(m.Almacen));
        Assert.Equal(new AlmacenConsultadoPrueba(true, false), (await PreguntarAsync(dañados)).Item1);
        Assert.Null((await PreguntarAsync(Guid.NewGuid().ToString())).Item1);

        // Con un solo vendible activo (el de la sucursal) el contrato lo da; el no vendible no cuenta.
        await e.EjecutarAsync($"UPDATE inv_almacen SET activo = 0 WHERE id = UUID_TO_BIN('{otro}')");
        Assert.Equal(new AlmacenConsultadoPrueba(false, true), (await PreguntarAsync(otro)).Item1);
        Assert.Equal(Guid.Parse(m.Almacen), (await PreguntarAsync(m.Almacen)).Item2);

        // Un almacén de otra sucursal no existe para quien pregunta.
        await e.EjecutarAsync($"UPDATE inv_almacen SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{dañados}')");
        Assert.Null((await PreguntarAsync(dañados)).Item1);
    }

    private sealed record AlmacenConsultadoPrueba(bool Activo, bool Vendible);

    private sealed record Respuesta(AlmacenConsultadoPrueba? Almacen, Guid? Unico);

    [Fact(Timeout = 240_000)]
    public async Task SPEC_COM_001_sin_almacen_la_recepcion_usa_el_unico_vendible_y_lo_danado_a_no_vendible_exige_un_almacen_no_vendible()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        async Task<RespuestaHttp> SinAlmacenAsync(string documento, decimal recibida, decimal danada, string? almacenDanados = null)
        {
            var compraId = Guid.CreateVersion7();
            var linea = Guid.CreateVersion7();
            var creada = await e.PublicarAsync("/api/v1/com/compras", m.Admin, new { compraId, proveedorId = m.Proveedor, documentoProveedor = documento, lineas = new[] { MarcoDeCompras.LineaDeCompra(linea, m.Producto, 10m, 10m) } });
            Assert.Equal(HttpStatusCode.Created, creada.Estado);
            return await m.RecibirAsync(m.Admin, compraId.ToString(), new { recepcionId = Guid.CreateVersion7(), lineas = new[] { new { recepcionLineaId = Guid.CreateVersion7(), compraLineaId = linea, cantidadRecibida = recibida, cantidadDanada = danada, almacenDanadosId = almacenDanados } } });
        }

        var unico = await SinAlmacenAsync("FAC-A1", 2m, 0m);
        Assert.Equal(HttpStatusCode.Created, unico.Estado);
        Assert.Equal(m.Almacen, unico.Propiedad("almacenId"));

        // Con dos vendibles nadie decide por la persona; un no vendible no cuenta.
        var dañados = await e.AlmacenAsync(m.Admin, "DAN", "noVendible");
        Assert.Equal(HttpStatusCode.Created, (await SinAlmacenAsync("FAC-A2", 1m, 0m)).Estado);
        var segundo = await e.AlmacenAsync(m.Admin, "SEGUNDO");
        var ambiguo = await SinAlmacenAsync("FAC-A3", 1m, 0m);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ambiguo.Estado);
        Assert.Equal("com.almacen.no_definido", ambiguo.Codigo);
        await e.EjecutarAsync($"UPDATE inv_almacen SET activo = 0 WHERE id = UUID_TO_BIN('{segundo}')");

        // Lo dañado a no vendible: el destino debe ser un almacén no vendible.
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/core/parametros/com.danados_destino", m.Admin, new { nivel = "sucursal", valor = "noVendible" })).Estado);
        var vendible = await SinAlmacenAsync("FAC-A4", 3m, 2m, m.Almacen);
        Assert.Equal("com.almacen.no_valido", vendible.Codigo);
        // IT-298 H5 (§5.1, efectos 4): sin destino ni parámetro, lo dañado va al único almacén no vendible activo.
        var sinDestino = await SinAlmacenAsync("FAC-A5", 3m, 2m);
        Assert.True(sinDestino.Estado == HttpStatusCode.Created, sinDestino.Texto);
        Assert.Equal(2m, await e.ExistenciaAsync(m.Producto, dañados));
        var otroNoVendible = await e.AlmacenAsync(m.Admin, "DAN2", "noVendible");
        var dosNoVendibles = await SinAlmacenAsync("FAC-A7", 3m, 2m);
        Assert.Equal("com.almacen.no_definido", dosNoVendibles.Codigo);
        await e.EjecutarAsync($"UPDATE inv_almacen SET activo = 0 WHERE id = UUID_TO_BIN('{otroNoVendible}')");
        var ok = await SinAlmacenAsync("FAC-A6", 3m, 2m, dañados);
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.NotNull(ok.Cuerpo.GetProperty("lineas")[0].GetProperty("movimientoDanadosId").GetString());
        Assert.Equal(4m, await e.ExistenciaAsync(m.Producto, dañados));
        Assert.Equal(9m, await e.ExistenciaAsync(m.Producto, m.Almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
