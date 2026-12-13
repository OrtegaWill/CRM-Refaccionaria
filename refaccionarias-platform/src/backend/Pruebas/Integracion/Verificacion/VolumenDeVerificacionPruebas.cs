using System.Diagnostics;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Verificacion;

/// <summary>
/// IT-154 (PI-PLA-06 y 07): cuánto tarda <c>verificar-datos</c> en VEN, COM e INV con volumen. Solo corre con <c>PLATAFORMA_VOLUMEN_VERIFICAR=1</c> (no en la CI).
/// Catálogo y movimientos del entorno de referencia de los requisitos no funcionales (50,000 productos y 2 millones de movimientos); documentos de venta por
/// omisión 500,000 (NFR-ESC-02 llega a un millón: <c>PLATAFORMA_VOLUMEN_VERIFICAR_DOCUMENTOS</c>). Datos ficticios y sanos.
/// Meta: el comando entero en 5 minutos o menos, alrededor del 2 % de las 4 horas de recuperación (NFR-RES-04, provisional), y ninguna consulta cortada por el
/// límite de la orden (una consulta cortada sale como «no se pudo comprobar»).
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeVerificacionPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Productos = 50_000;
    private const int Movimientos = 2_000_000;
    private const int Compras = 20_000;
    private const int LineasDeCompra = 100_000;
    private static readonly TimeSpan Meta = TimeSpan.FromMinutes(5);

    [Fact(Timeout = 520_000)]
    public async Task PI_PLA_06_volumen_verificar_datos_de_ventas_compras_e_inventarios_termina_a_tiempo()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_VERIFICAR") != "1")
        {
            return;
        }

        var documentos = int.TryParse(Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_VERIFICAR_DOCUMENTOS"), out var pedidos) ? pedidos : 500_000;
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var guardia = Stopwatch.StartNew();
        await CargarAsync(e, t, documentos);
        Anotar($"Carga: {guardia.Elapsed.TotalSeconds:0.0} s; documentos {documentos}, movimientos {Movimientos}, líneas de compra {LineasDeCompra}");

        await e.EjecutarAsync("TRUNCATE TABLE performance_schema.events_statements_summary_by_digest");
        guardia.Restart();
        var (_, texto) = await VerificarDatosPruebas.VerificarAsync(e.Cadena);
        var total = guardia.Elapsed;
        Anotar($"verificar-datos: {total.TotalSeconds:0.0} s");
        Anotar(texto);
        for (var i = 0; i < 10; i++)
        {
            Anotar(await e.ConsultarEscalarAsync<string>(
                "SELECT CONCAT(ROUND(SUM_TIMER_WAIT / 1e12, 2), ' s en ', COUNT_STAR, ' (peor ', ROUND(MAX_TIMER_WAIT / 1e12, 2), ' s): ', LEFT(DIGEST_TEXT, 260)) "
                + $"FROM performance_schema.events_statements_summary_by_digest WHERE SCHEMA_NAME = DATABASE() ORDER BY SUM_TIMER_WAIT DESC LIMIT 1 OFFSET {i}"));
        }

        foreach (var modulo in new[] { "ven", "com", "inv" })
        {
            Assert.Contains($"pasa  {modulo}.", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("FALLA " + modulo, texto, StringComparison.Ordinal);
        }

        Assert.Contains($"ven.totales: revisados={documentos} fallas=0", texto, StringComparison.Ordinal);
        Assert.True(total <= Meta, $"verificar-datos tardó {total.TotalSeconds:0} s; meta {Meta.TotalSeconds:0} s");
    }

    private void Anotar(string linea)
    {
        salida.WriteLine(linea);
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_VERIFICAR_SALIDA") is { Length: > 0 } ruta)
        {
            File.AppendAllText(ruta, linea + Environment.NewLine);
        }
    }

    private async Task CargarAsync(EscenarioDeSesion e, Tienda t, int documentos)
    {
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        const string Admin = "(SELECT id FROM core_usuario WHERE nombre_acceso = 'admin')";
        const string SinRevisar = "SET unique_checks = 0; SET foreign_key_checks = 0; ";
        const string Huella = "REPEAT('a', 64)";
        var almacen = $"UUID_TO_BIN('{t.Almacen}')";
        var producto = await e.ProductoAsync(t, "VER-1", 100m);
        Anotar("Producto base " + producto);

        // El buffer del contenedor de pruebas es de 256 MB; un servidor de sucursal de 16 GB da más. Solo en esta medición.
        await e.EjecutarAsync("SET GLOBAL innodb_buffer_pool_size = 1073741824");
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL)");
        await e.EjecutarAsync(
            "SET SESSION cte_max_recursion_depth = 5000; INSERT INTO numeros_prueba (i, id) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) "
            + $"SELECT a.i + (b.i - 1) * 1000, UUID_TO_BIN(UUID(), 1) FROM n a CROSS JOIN n b WHERE b.i <= {Math.Max(documentos, 100_000) / 1000}");
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT id, {empresa}, 'producto', CONCAT('VOL-', LPAD(i, 6, '0')), CONCAT('Producto de volumen ', i), UUID_TO_BIN('{t.Unidad}'), 1, 'activo', UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Productos}");

        // INV: cuarenta entradas por producto y el saldo que suman.
        for (var vuelta = 0; vuelta < Movimientos / Productos; vuelta++)
        {
            await e.EjecutarAsync(
                SinRevisar + "INSERT INTO inv_movimiento (id, empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, existencia_resultante, costo_promedio_resultante, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, {sucursal}, id, {almacen}, 'entrada_compra', 1, 1, 10, 'vol.carga', UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1), {vuelta + 1}, 10, DATE_ADD('2025-01-01', INTERVAL {vuelta} DAY) "
                + $"FROM numeros_prueba WHERE i <= {Productos}");
        }

        await e.EjecutarAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, {sucursal}, id, {almacen}, {Movimientos / Productos}, 0, 0, UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Productos}");

        // VEN: documentos de una línea con su impuesto, en la serie de la tienda.
        for (var desde = 1; desde <= documentos; desde += 100_000)
        {
            var rango = $"BETWEEN {desde} AND {desde + 99_999}";
            await e.EjecutarAsync(
                SinRevisar + "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, "
                + "total, importe_pagado, saldo_por_pagar, fecha_local, huella, creado_en) "
                + $"SELECT id, {empresa}, {sucursal}, 'S1V-', i, CONCAT('S1V-', LPAD(i, 7, '0')), id, 'Cliente Ficticio de Volumen', {Admin}, 'USD', 1, 100, 0, 16, 116, 116, 0, '2026-01-01', "
                + $"{Huella}, DATE_ADD('2025-01-01', INTERVAL i * 30 SECOND) FROM numeros_prueba WHERE i {rango}");
            await e.EjecutarAsync(
                SinRevisar + "INSERT INTO ven_documento_linea (id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, lista_precio_id, precio_lista, "
                + "precio_aplicado, base, importe, costo_unitario, almacen_id, creado_en) "
                + $"SELECT id, {empresa}, {sucursal}, id, 1, id, 'producto', 'VOL', 'Artículo de volumen', 'PZA', 'Pieza', 1, UUID_TO_BIN('{t.Lista}'), 116, 116, 100, 116, 10, {almacen}, "
                + $"DATE_ADD('2025-01-01', INTERVAL i * 30 SECOND) FROM numeros_prueba WHERE i {rango}");
            await e.EjecutarAsync(
                SinRevisar + "INSERT INTO ven_documento_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) "
                + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, id, 1, 'IVA16', 'IVA 16 %', 16, 16 FROM numeros_prueba WHERE i {rango}");
        }

        // COM: compras de cinco líneas, una recepción por compra, historial de costo y una devolución por cada veinte compras.
        await e.EjecutarAsync(
            SinRevisar + "INSERT INTO com_compra (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, documento_proveedor, estado, importe_total, huella, creado_en) "
            + $"SELECT id, {empresa}, {sucursal}, 'VC-', i, CONCAT('VC-', i), id, CONCAT('DOC-', i), 'recibida', 500, {Huella}, UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Compras}");
        await e.EjecutarAsync(
            SinRevisar + "INSERT INTO com_compra_linea (id, empresa_id, sucursal_id, compra_id, orden, concepto_id, cantidad, costo_unitario, importe, creado_en) "
            + $"SELECT n.id, {empresa}, {sucursal}, c.id, 1 + n.i DIV {Compras}, n.id, 10, 10, 100, UTC_TIMESTAMP(3) FROM numeros_prueba n JOIN numeros_prueba c ON c.i = 1 + (n.i - 1) MOD {Compras} WHERE n.i <= {LineasDeCompra}");
        await e.EjecutarAsync(
            SinRevisar + "INSERT INTO com_recepcion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, compra_id, almacen_id, huella, creado_en, creado_por) "
            + $"SELECT id, {empresa}, {sucursal}, 'VR-', i, CONCAT('VR-', i), id, {almacen}, {Huella}, UTC_TIMESTAMP(3), {Admin} FROM numeros_prueba WHERE i <= {Compras}");
        await e.EjecutarAsync(
            SinRevisar + "INSERT INTO com_recepcion_linea (id, empresa_id, sucursal_id, recepcion_id, compra_linea_id, cantidad_recibida, costo_unitario, creado_en) "
            + $"SELECT n.id, {empresa}, {sucursal}, c.id, n.id, 10, 10, UTC_TIMESTAMP(3) FROM numeros_prueba n JOIN numeros_prueba c ON c.i = 1 + (n.i - 1) MOD {Compras} WHERE n.i <= {LineasDeCompra}");
        await e.EjecutarAsync(
            SinRevisar + "INSERT INTO com_costo_historial (id, empresa_id, sucursal_id, proveedor_id, concepto_id, costo_unitario, recepcion_linea_id, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, {sucursal}, id, id, 10, id, UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {LineasDeCompra}");
        await e.EjecutarAsync(
            SinRevisar + "INSERT INTO com_devolucion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, recepcion_id, motivo_id, huella, creado_en, creado_por) "
            + $"SELECT id, {empresa}, {sucursal}, 'VD-', i, CONCAT('VD-', i), id, id, {Huella}, UTC_TIMESTAMP(3), {Admin} FROM numeros_prueba WHERE i <= {Compras / 20}");
        await e.EjecutarAsync(
            SinRevisar + "INSERT INTO com_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, recepcion_linea_id, origen, cantidad, almacen_id, movimiento_id, costo_unitario, costo_recepcion, creado_en) "
            + $"SELECT id, {empresa}, {sucursal}, id, id, 'vendible', 1, {almacen}, id, 10, 10, UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Compras / 20}");

        // Las series quedan por delante de lo cargado, para que la comprobación de folios recorra lo mismo que con datos sanos.
        await e.EjecutarAsync($"UPDATE core_serie_folio SET siguiente = {documentos + 1000} WHERE tipo_documento = 'ven.documento'");
        foreach (var (tipo, prefijo) in new[] { ("com.compra", "VC-"), ("com.recepcion", "VR-"), ("com.devolucion", "VD-") })
        {
            await e.EjecutarAsync(
                "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, creado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), {empresa}, {sucursal}, '{tipo}', '{prefijo}', {Compras + 1}, 6, UTC_TIMESTAMP(3))");
        }

        await e.EjecutarAsync(
            "ANALYZE TABLE cat_concepto, inv_movimiento, inv_saldo, ven_documento, ven_documento_linea, ven_documento_linea_impuesto, com_compra, com_compra_linea, com_recepcion, com_recepcion_linea, com_costo_historial, com_devolucion, com_devolucion_linea");
        Assert.Equal(documentos, await e.ContarAsync("ven_documento"));
        Assert.Equal(Movimientos, await e.ContarAsync("inv_movimiento"));
    }
}
