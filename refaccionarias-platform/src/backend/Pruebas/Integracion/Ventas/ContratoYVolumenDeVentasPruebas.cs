using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-040 criterios 11 y 12. <b>Contrato:</b> los nombres de campo que leen las pantallas (IT-033, <c>bibliotecas/nucleo/ventas/ventas.tipos.ts</c>), escritos aquí como literales (L4).
/// <b>Volumen:</b> con 1,000,000 de documentos, confirmar una venta de 10 líneas (NFR-REN-03: 2 segundos o menos) y consultar documentos. La carga tarda minutos: solo corre con
/// <c>PLATAFORMA_VOLUMEN_VEN=1</c> y se mide una vez en local. Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class ContratoYVolumenDeVentasPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private static string[] Campos(JsonElement objeto) => [.. objeto.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];

    private static string[] Ordenados(params string[] campos) => [.. campos.Order(StringComparer.Ordinal)];

    [Fact(Timeout = 240_000)]
    public async Task Criterio_12_las_respuestas_llevan_exactamente_los_campos_que_leen_las_pantallas()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "CON-1", 100m, existencia: 1m);
        var servicio = await e.ProductoAsync(t, "CON-S", 50m, tipo: "servicio");
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio del Contrato", new { descuentoPorcentaje = 5m, version = 0 });

        // Calcular: CalculoDePrecios, LineaCalculada y TotalesDeCalculo.
        var calculo = await e.CalcularAsync(t.Admin, [new(producto, 2m), new(servicio, 1m)], cliente);
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        Assert.Equal(Ordenados("fechaOperacion", "moneda", "preciosConImpuesto", "lineas", "totales"), Campos(calculo.Cuerpo));
        Assert.Equal(Ordenados("subtotal", "descuentoTotal", "impuestos", "total"), Campos(calculo.Cuerpo.GetProperty("totales")));
        var conFaltante = calculo.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(
            Ordenados(
                "lineaId", "conceptoId", "tipo", "codigo", "nombre", "unidad", "cantidad", "listaPrecioId", "precioLista", "origenPrecio", "descuentos", "descuento", "precioAplicado", "importeBruto", "base", "impuestos",
                "importe", "existencia", "faltante", "requiereAutorizacion", "advertencias"),
            Campos(conFaltante));
        Assert.Equal(Ordenados("clave", "nombre"), Campos(conFaltante.GetProperty("unidad")));
        Assert.Equal(Ordenados("tipo", "porcentaje", "monto"), Campos(conFaltante.GetProperty("descuento")));
        Assert.Equal(Ordenados("tipo", "porcentaje", "aplicado"), Campos(conFaltante.GetProperty("descuentos")[0]));
        Assert.Equal(Ordenados("clave", "nombre", "tasa", "monto"), Campos(conFaltante.GetProperty("impuestos")[0]));
        Assert.Equal(Ordenados("almacenId", "disponible"), Campos(conFaltante.GetProperty("existencia")));
        Assert.Equal(Ordenados("cantidad"), Campos(conFaltante.GetProperty("faltante")));

        // Lo opcional se omite, no viaja en null: un servicio no tiene existencia ni faltante.
        var deServicio = calculo.Cuerpo.GetProperty("lineas")[1];
        Assert.False(deServicio.TryGetProperty("existencia", out _));
        Assert.False(deServicio.TryGetProperty("faltante", out _));
        var conExcepcion = (await e.CalcularAsync(t.Admin, [new(servicio, 1m, DescuentoManual: 50m)])).Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(Ordenados("accion", "valorSolicitado", "unidad", "limiteUsuario"), Campos(conExcepcion.GetProperty("requiereAutorizacion")[0]));
        Assert.Equal("porcentaje", conExcepcion.GetProperty("requiereAutorizacion")[0].GetProperty("unidad").GetString());

        // BR-VEN-003: lineas al nivel del error, con los campos de LineaConFaltante.
        var faltante = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 2m)], 200m);
        Assert.Equal(Ordenados("tipo", "codigo", "mensaje", "detalle", "correlacion", "lineas", "enRed", "negativoPermitido"), Campos(faltante.Cuerpo));
        // IT-460: el bloque informativo de existencia en otras sucursales, solo en este 422 (no en el 409 ni en el desactualizado).
        Assert.Equal(Ordenados("consultada", "conceptos"), Campos(faltante.Cuerpo.GetProperty("enRed")));
        Assert.Equal(Ordenados("lineaId", "conceptoId", "solicitada", "disponible", "almacenId"), Campos(faltante.Cuerpo.GetProperty("lineas")[0]));

        // Confirmar: VentaConfirmada.
        var documentoId = EscenarioVentas.NuevoId();
        var venta = await e.VenderAsync(t.Admin, documentoId, [new(producto, 1m), new(servicio, 1m)], 142.50m, cliente, observaciones: "Entregar en mostrador");
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.Equal(
            Ordenados(
                "id", "folio", "estado", "moneda", "preciosConImpuesto", "subtotal", "descuentoTotal", "impuestos", "total", "aCredito", "importeACredito", "importePagado", "cambio", "saldoPorPagar", "lineas",
                "version"),
            Campos(venta.Cuerpo));
        Assert.Equal(Ordenados("lineaId", "cantidad", "importe"), Campos(venta.Cuerpo.GetProperty("lineas")[0]));

        // 409 de un documento ya confirmado: documentoId y folio al nivel del error.
        var repetido = await e.VenderAsync(t.Admin, documentoId, [new(servicio, 1m)], 50m);
        Assert.Equal(Ordenados("tipo", "codigo", "mensaje", "detalle", "correlacion", "documentoId", "folio"), Campos(repetido.Cuerpo));
        var desactualizado = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(servicio, 1m)], 1m);
        Assert.Equal(Ordenados("tipo", "codigo", "mensaje", "detalle", "correlacion", "calculo"), Campos(desactualizado.Cuerpo));
        Assert.Equal(Campos(calculo.Cuerpo), Campos(desactualizado.Cuerpo.GetProperty("calculo")));

        // Consultar: la página y ElementoDeDocumento; DocumentoDetalle y LineaDeDetalle.
        var lista = await e.ObtenerAsync("/api/v1/ven/documentos?pagina=1&tamano=50", t.Admin);
        Assert.Equal(Ordenados("datos", "pagina", "tamano", "total"), Campos(lista.Cuerpo));
        Assert.Equal(Ordenados("id", "folio", "estado", "cliente", "vendedor", "total", "saldoPorPagar", "aCredito", "creadoEn", "unidad"), Campos(lista.Cuerpo.GetProperty("datos")[0]));
        Assert.Equal(Ordenados("id", "nombre"), Campos(lista.Cuerpo.GetProperty("datos")[0].GetProperty("vendedor")));
        var detalle = await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", t.Admin);
        Assert.Equal(
            Ordenados(
                "id", "folio", "estado", "clase", "origen", "cliente", "vendedor", "turnoId", "moneda", "preciosConImpuesto", "subtotal", "descuentoTotal", "impuestos", "total", "aCredito", "importeACredito",
                "saldoPorPagar", "lineas", "cancelacion", "devuelto", "version", "creadoEn", "unidad"),
            Campos(detalle.Cuerpo));
        Assert.Equal(
            Ordenados(
                "id", "conceptoId", "tipo", "codigo", "descripcion", "unidad", "cantidad", "listaPrecioId", "precioLista", "origenPrecio", "descuento", "precioAplicado", "base", "impuestos", "importe", "costoUnitario", "margen",
                "almacenId", "surtidaPorOrigen", "cantidadDevuelta", "autorizaciones"),
            Campos(detalle.Cuerpo.GetProperty("lineas")[0]));

        // Reglas de descuento: ReglaDeDescuento.
        var regla = await e.PublicarAsync("/api/v1/ven/reglas-descuento", t.Admin, new { tipo = "volumen", nombre = "Por volumen", cantidadMinima = 6m, porcentaje = 4m, vigenteDesde = "2026-11-01T00:00:00Z" });
        Assert.True(regla.Estado == HttpStatusCode.Created, regla.Texto);
        Assert.Equal(Ordenados("id", "tipo", "nombre", "conceptoId", "categoriaId", "cantidadMinima", "porcentaje", "vigenteDesde", "vigenteHasta", "activa", "version"), Campos(regla.Cuerpo));
        Assert.Equal(Ordenados("datos", "pagina", "tamano", "total"), Campos((await e.ObtenerAsync("/api/v1/ven/reglas-descuento?pagina=1&tamano=50&tipo=volumen&activa=true", t.Admin)).Cuerpo));

        // El 428 de una excepción, con los campos que lee el diálogo de autorización.
        var requiere = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(servicio, 1m, DescuentoManual: 50m)], 25m);
        Assert.Equal(Ordenados("tipo", "solicitudId", "accion", "motivoRequerido", "valorSolicitado", "unidad", "limiteUsuario", "descripcion", "detalles"), Campos(requiere.Cuerpo).Where(c => c != "correlacion").ToArray());
    }

    [Fact(Timeout = 1_500_000)]
    public async Task NFR_REN_03_con_un_millon_de_documentos_confirmar_una_venta_de_diez_lineas_y_consultar_documentos()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_VEN") != "1")
        {
            return;
        }

        // Un millón por omisión; PLATAFORMA_VOLUMEN_VEN_DOCUMENTOS permite medir con menos si el servidor no da para la carga completa (múltiplos de 100,000).
        var documentos = int.TryParse(Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_VEN_DOCUMENTOS"), out var pedidos) ? pedidos : 1_000_000;
        const int Repeticiones = 15;
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var productos = new List<string>();
        for (var i = 0; i < 10; i++)
        {
            productos.Add(await e.ProductoAsync(t, "VOL-" + i, 100m + i, existencia: 100_000m));
        }

        var cliente = await e.ClienteAsync(t, "Cliente Ficticio de Volumen", new { descuentoPorcentaje = 5m, version = 0 });
        var guardia = Stopwatch.StartNew();

        // Un millón de documentos, cada uno con una línea y su impuesto; uno de cada cien, pendiente de cobro. Folios con otra serie para no chocar con los de la prueba.
        await e.EjecutarAsync("SET SESSION cte_max_recursion_depth = 2000000");
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL, linea BINARY(16) NOT NULL)");
        await e.EjecutarAsync(
            "INSERT INTO numeros_prueba (i, id, linea) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) "
            + "SELECT a.i + (b.i - 1) * 1000, UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1) FROM n a CROSS JOIN n b");
        for (var desde = 1; desde <= documentos; desde += 100_000)
        {
            var rango = $"BETWEEN {desde} AND {desde + 99_999}";
            await e.EjecutarAsync(
                "SET unique_checks = 0; SET foreign_key_checks = 0; "
                + "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, "
                + "total, importe_pagado, saldo_por_pagar, fecha_local, huella, creado_en) "
                + $"SELECT n.id, UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'VOL-', n.i, CONCAT('VOL-', LPAD(n.i, 7, '0')), UUID_TO_BIN('{cliente}'), "
                + "'Cliente Ficticio de Volumen', (SELECT id FROM core_usuario WHERE nombre_acceso = 'admin'), 'USD', 1, 100, 0, 16, 116, IF(n.i MOD 100 = 0, 0, 116), IF(n.i MOD 100 = 0, 116, 0), '2026-01-01', "
                + $"REPEAT('a', 64), DATE_ADD('2025-01-01', INTERVAL n.i * 30 SECOND) FROM numeros_prueba n WHERE n.i {rango}");
            await e.EjecutarAsync(
                "SET unique_checks = 0; SET foreign_key_checks = 0; "
                + "INSERT INTO ven_documento_linea (id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, lista_precio_id, precio_lista, "
                + "precio_aplicado, base, importe, costo_unitario, almacen_id, creado_en) "
                + $"SELECT n.linea, UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), n.id, 1, UUID_TO_BIN('{productos[0]}'), 'producto', 'VOL-0', 'Artículo de volumen', 'PZA', "
                + $"'Pieza', 1, UUID_TO_BIN('{t.Lista}'), 116, 116, 100, 116, 10, UUID_TO_BIN('{t.Almacen}'), DATE_ADD('2025-01-01', INTERVAL n.i * 30 SECOND) FROM numeros_prueba n WHERE n.i {rango}");
            await e.EjecutarAsync(
                "SET unique_checks = 0; SET foreign_key_checks = 0; INSERT INTO ven_documento_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) "
                + $"SELECT UUID_TO_BIN(UUID(), 1), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), n.linea, 1, 'IVA16', 'IVA 16 %', 16, 16 FROM numeros_prueba n WHERE n.i {rango}");
        }

        await e.EjecutarAsync("ANALYZE TABLE ven_documento, ven_documento_linea, ven_documento_linea_impuesto");
        salida.WriteLine($"Carga: {guardia.Elapsed.TotalSeconds:0.0} s; documentos: {await e.ContarAsync("ven_documento")}; líneas: {await e.ContarAsync("ven_documento_linea")}");
        Assert.Equal(documentos, await e.ContarAsync("ven_documento"));
        var peor = new Dictionary<string, double>();

        async Task Medir(string nombre, Func<Task<RespuestaHttp>> peticion, HttpStatusCode esperado)
        {
            var tiempos = new List<double>();
            for (var i = 0; i < Repeticiones; i++)
            {
                var reloj = Stopwatch.StartNew();
                var r = await peticion();
                reloj.Stop();
                Assert.True(r.Estado == esperado, r.Texto);
                tiempos.Add(reloj.Elapsed.TotalMilliseconds);
            }

            tiempos.Sort();
            peor[nombre] = tiempos[^1];
            salida.WriteLine($"{nombre}: mediana {tiempos[tiempos.Count / 2]:0} ms, peor {tiempos[^1]:0} ms ({Repeticiones} corridas)");
        }

        LineaDePrueba[] DiezLineas() => [.. productos.Select((p, i) => new LineaDePrueba(p, i + 1m))];
        var total = (await e.CalcularAsync(t.Admin, DiezLineas(), cliente)).Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal();
        await Medir("Calcular 10 líneas", () => e.CalcularAsync(t.Admin, DiezLineas(), cliente), HttpStatusCode.OK);
        await Medir("Confirmar una venta de 10 líneas", () => e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), DiezLineas(), total, cliente, clave: Guid.NewGuid().ToString("N")), HttpStatusCode.Created);
        var reciente = await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(id)) FROM ven_documento WHERE folio_serie = 'S1V-' ORDER BY folio_numero DESC LIMIT 1");
        await Medir("Documentos, primera página", () => e.ObtenerAsync("/api/v1/ven/documentos?tamano=50", t.Admin), HttpStatusCode.OK);
        await Medir("Documentos por folio exacto", () => e.ObtenerAsync("/api/v1/ven/documentos?folio=VOL-0500000", t.Admin), HttpStatusCode.OK);
        await Medir("Documentos pendientes de cobro", () => e.ObtenerAsync("/api/v1/ven/documentos?pendienteDeCobro=true&tamano=50", t.Admin), HttpStatusCode.OK);
        await Medir("Documentos de un rango de fechas", () => e.ObtenerAsync("/api/v1/ven/documentos?desde=2025-06-01&hasta=2025-06-02&tamano=50", t.Admin), HttpStatusCode.OK);
        await Medir("Documentos, página lejana", () => e.ObtenerAsync("/api/v1/ven/documentos?pagina=900&tamano=50", t.Admin), HttpStatusCode.OK);
        await Medir("Detalle de un documento", () => e.ObtenerAsync($"/api/v1/ven/documentos/{reciente}", t.Admin), HttpStatusCode.OK);

        // NFR-REN-03: confirmar 10 líneas en 2 segundos o menos. Las consultas no tienen meta en la especificación: se reportan.
        Assert.True(peor["Confirmar una venta de 10 líneas"] <= 2000, $"Confirmar tardó {peor["Confirmar una venta de 10 líneas"]:0} ms");
    }
}
