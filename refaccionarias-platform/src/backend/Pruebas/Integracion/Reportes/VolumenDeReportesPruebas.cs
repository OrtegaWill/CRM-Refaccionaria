using System.Diagnostics;
using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 1, NFR-REN-06 y NFR-REN-03: con un millón de documentos (tres líneas cada uno, con impuesto; una vigésima parte cancelada y una décima parte devuelta) repartidos en cuatro años, cada reporte
/// de ventas de un mes responde en 10 segundos o menos y una venta de mostrador simultánea no se frena. Solo corre con <c>PLATAFORMA_VOLUMEN_REP=1</c> (fuera de la CI);
/// <c>PLATAFORMA_VOLUMEN_REP_DOCS</c> cambia el número de documentos. Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeReportesPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private static async Task<List<string>> ExplainAsync(string cadena, string consulta)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var orden = new MySqlCommand("EXPLAIN " + consulta, conexion);
        await using var lector = await orden.ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add($"{lector.GetString(lector.GetOrdinal("table"))}:{(lector.IsDBNull(lector.GetOrdinal("type")) ? "-" : lector.GetString(lector.GetOrdinal("type")))}:{(lector.IsDBNull(lector.GetOrdinal("key")) ? "-" : lector.GetString(lector.GetOrdinal("key")))}:{lector.GetInt64(lector.GetOrdinal("rows"))}");
        }

        return filas;
    }

    [Fact(Timeout = 3_000_000)]
    public async Task NFR_REN_06_con_un_millon_de_documentos_cada_reporte_de_ventas_de_un_mes_tarda_10_segundos_o_menos_y_la_venta_simultanea_no_se_frena()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_REP") != "1")
        {
            return;
        }

        var documentos = int.Parse(Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_REP_DOCS") ?? "1000000", CultureInfo.InvariantCulture);
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var e = c.E;
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        var motivo = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), {empresa}, 'V1', 'Motivo V1', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        var cliente = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(cliente_id) FROM ven_documento LIMIT 1");
        var vendedores = await e.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(BIN_TO_UUID(id)) FROM core_usuario WHERE nombre_acceso IN ('reportero', 'vendedor-propio')");
        var v1 = vendedores.Split(',')[0];
        var v2 = vendedores.Split(',')[1];
        var guardia = Stopwatch.StartNew();

        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync(
            $"INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE a.i + (b.i - 1) * 1000 <= {documentos}");
        const string Sin = "SET unique_checks = 0; SET foreign_key_checks = 0; ";
        var momento = $"DATE_ADD('2023-01-01', INTERVAL n.i * {126_230_400 / documentos} SECOND)";
        for (var desde = 1; desde <= documentos; desde += 20_000)
        {
            var hasta = Math.Min(desde + 19_999, documentos);
            var rango = $" WHERE n.i BETWEEN {desde} AND {hasta}";
            await e.EjecutarAsync(
                Sin + "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, importe_pagado, "
                + $"saldo_por_pagar, fecha_local, huella, creado_en) SELECT UNHEX(MD5(CONCAT('d', n.i))), {empresa}, {sucursal}, 'VOL-', n.i, CONCAT('VOL-', LPAD(n.i, 7, '0')), UUID_TO_BIN('{cliente}'), 'Cliente Ficticio de Volumen', "
                + $"IF(n.i MOD 2 = 0, UUID_TO_BIN('{v1}'), UUID_TO_BIN('{v2}')), (SELECT moneda FROM core_empresa LIMIT 1), 1, 300, 0, 48, 348, 348, 0, '2026-01-01', REPEAT('a', 64), {momento} FROM numeros_prueba n" + rango);
            await e.EjecutarAsync(
                Sin + "INSERT INTO ven_documento_linea (id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, marca_nombre, categoria_nombre, unidad_clave, unidad_nombre, cantidad, "
                + $"lista_precio_id, precio_lista, precio_aplicado, base, importe, costo_unitario, creado_en) SELECT UNHEX(MD5(CONCAT('l', n.i, '-', k.i))), {empresa}, {sucursal}, UNHEX(MD5(CONCAT('d', n.i))), k.i, "
                + $"UUID_TO_BIN('{c.P1}'), 'producto', CONCAT('VOL-', k.i), CONCAT('Artículo de volumen ', k.i), CONCAT('Marca ', n.i MOD 20), CONCAT('Categoría ', n.i MOD 8), 'PZA', 'Pieza', 1, "
                + $"UNHEX(MD5('lista')), 116, 116, 100, 116, 40.5, {momento} FROM numeros_prueba n JOIN (SELECT 1 AS i UNION ALL SELECT 2 UNION ALL SELECT 3) k" + rango);
            await e.EjecutarAsync(
                Sin + "INSERT INTO ven_documento_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) "
                + $"SELECT UNHEX(MD5(CONCAT('t', n.i, '-', k.i))), {empresa}, UNHEX(MD5(CONCAT('l', n.i, '-', k.i))), 1, 'IVA', 'IVA', 16, 16 FROM numeros_prueba n JOIN (SELECT 1 AS i UNION ALL SELECT 2 UNION ALL SELECT 3) k" + rango);
            await e.EjecutarAsync(
                Sin + "INSERT INTO ven_cancelacion (id, empresa_id, sucursal_id, documento_id, motivo_id, importe, creado_en) "
                + $"SELECT UNHEX(MD5(CONCAT('c', n.i))), {empresa}, {sucursal}, UNHEX(MD5(CONCAT('d', n.i))), UUID_TO_BIN('{motivo}'), 348, DATE_ADD({momento}, INTERVAL 1 HOUR) FROM numeros_prueba n" + rango + " AND n.i MOD 20 = 0");
            await e.EjecutarAsync(
                Sin + "INSERT INTO ven_devolucion (id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_caja, importe_reembolsado, creado_en) "
                + $"SELECT UNHEX(MD5(CONCAT('v', n.i))), {empresa}, {sucursal}, UNHEX(MD5(CONCAT('d', n.i))), 'VD-', n.i, CONCAT('VD-', LPAD(n.i, 7, '0')), 'reembolso', UUID_TO_BIN('{motivo}'), 116, 116, 116, DATE_ADD({momento}, INTERVAL 1 DAY) FROM numeros_prueba n" + rango + " AND n.i MOD 20 <> 0 AND n.i MOD 10 = 0");
            await e.EjecutarAsync(
                Sin + "INSERT INTO ven_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, documento_id, linea_id, numero, concepto_id, cantidad, importe, base, destino, costo_unitario, creado_en) "
                + $"SELECT UNHEX(MD5(CONCAT('x', n.i))), {empresa}, {sucursal}, UNHEX(MD5(CONCAT('v', n.i))), UNHEX(MD5(CONCAT('d', n.i))), UNHEX(MD5(CONCAT('l', n.i, '-1'))), 1, UUID_TO_BIN('{c.P1}'), 1, 116, 100, 'noReingresa', 40.5, DATE_ADD({momento}, INTERVAL 1 DAY) FROM numeros_prueba n" + rango + " AND n.i MOD 20 <> 0 AND n.i MOD 10 = 0");
            // Una venta de cada diez lleva autorización de margen (IT-056 parte 3), y una autorización de CORE por cada cuatro documentos (excepciones).
            await e.EjecutarAsync(
                Sin + "INSERT INTO ven_documento_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id, heredada) "
                + $"SELECT UNHEX(MD5(CONCAT('m', n.i))), {empresa}, UNHEX(MD5(CONCAT('l', n.i, '-1'))), 'ven.margen.autorizar', 'margen', UNHEX(MD5(CONCAT('a', n.i))), UUID_TO_BIN('{v1}'), 0 FROM numeros_prueba n" + rango + " AND n.i MOD 10 = 5");
            await e.EjecutarAsync(
                Sin + "INSERT INTO core_autorizacion (id, empresa_id, sucursal_id, accion, documento_tipo, documento_id, valor_solicitado, unidad, solicitante_id, autorizador_id, estado, solicitada_en, resuelta_en, vence_en, usada_en, creado_en) "
                + $"SELECT UNHEX(MD5(CONCAT('a', n.i))), {empresa}, {sucursal}, 'ven.margen.autorizar', 'ven.documento', UNHEX(MD5(CONCAT('d', n.i))), 12.5, 'porcentaje', UUID_TO_BIN('{v2}'), UUID_TO_BIN('{v1}'), 'usada', {momento}, {momento}, "
                + $"DATE_ADD({momento}, INTERVAL 1 HOUR), {momento}, {momento} FROM numeros_prueba n" + rango + " AND n.i MOD 4 = 1");
        }

        await e.EjecutarAsync("ANALYZE TABLE ven_documento, ven_documento_linea, ven_documento_linea_impuesto, ven_cancelacion, ven_devolucion, ven_devolucion_linea");
        salida.WriteLine($"Carga: {guardia.Elapsed.TotalSeconds:0.0} s; documentos: {await e.ContarAsync("ven_documento")}; lineas: {await e.ContarAsync("ven_documento_linea")}; cancelaciones: {await e.ContarAsync("ven_cancelacion")}");

        var emp = $"d.empresa_id = {empresa} AND d.sucursal_id IN ({sucursal})";
        var rangoD = "d.creado_en >= '2024-06-01 06:00:00' AND d.creado_en < '2024-07-01 06:00:00'";
        var rangoC = "c.creado_en >= '2024-06-01 06:00:00' AND c.creado_en < '2024-07-01 06:00:00'";
        foreach (var plan in new[]
        {
            $"SELECT CAST(BIN_TO_UUID(l.concepto_id) AS CHAR), SUM(l.base), 0, COUNT(DISTINCT d.id) FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id WHERE {emp} AND {rangoD} GROUP BY 1",
            $"SELECT CAST(BIN_TO_UUID(l.concepto_id) AS CHAR), SUM(i.monto) FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id JOIN ven_documento_linea_impuesto i ON i.linea_id = l.id WHERE {emp} AND {rangoD} GROUP BY 1",
            $"SELECT CAST(BIN_TO_UUID(l.concepto_id) AS CHAR), SUM(l.base) FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id JOIN ven_documento_linea l ON l.documento_id = d.id WHERE c.empresa_id = {empresa} AND c.sucursal_id IN ({sucursal}) AND {rangoC} GROUP BY 1",
            $"SELECT CAST(BIN_TO_UUID(l.concepto_id) AS CHAR), SUM(dl.importe), SUM(dl.base) FROM ven_devolucion v JOIN ven_devolucion_linea dl ON dl.devolucion_id = v.id JOIN ven_documento_linea l ON l.id = dl.linea_id JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id WHERE v.empresa_id = {empresa} AND v.sucursal_id IN ({sucursal}) AND v.creado_en >= '2024-06-01 06:00:00' AND v.creado_en < '2024-07-01 06:00:00' GROUP BY 1",
        })
        {
            salida.WriteLine("EXPLAIN: " + string.Join(" | ", await ExplainAsync(e.Cadena, plan)));
            var cronometro = Stopwatch.StartNew();
            await using var conexion = new MySqlConnection(e.Cadena);
            await conexion.OpenAsync();
            await using var orden = new MySqlCommand(plan, conexion) { CommandTimeout = 120 };
            await using var lector = await orden.ExecuteReaderAsync();
            var n = 0;
            while (await lector.ReadAsync())
            {
                n++;
            }

            salida.WriteLine($"  consulta directa: {cronometro.Elapsed.TotalSeconds:0.00} s, {n} filas");
        }

        var margenes = await EscenarioCatalogo.UsuarioAsync(e, "margen-volumen", ["rep.margen.consultar", "cat.costo.consultar", "core.bitacora.consultar"]);
        foreach (var plan in new[]
        {
            $"SELECT a.id, a.solicitada_en, a.accion FROM core_autorizacion a WHERE a.empresa_id = {empresa} AND a.sucursal_id IN ({sucursal}) AND a.solicitada_en >= '2024-06-01 06:00:00' AND a.solicitada_en < '2024-07-01 06:00:00' ORDER BY a.solicitada_en DESC, a.id LIMIT 50",
            $"SELECT d.id FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id JOIN ven_documento_linea_autorizacion a ON a.linea_id = l.id WHERE {emp} AND {rangoD} AND a.excepcion = 'margen' ORDER BY d.creado_en DESC, d.id, l.id, a.id LIMIT 50",
        })
        {
            var explicacion = string.Join(" | ", await ExplainAsync(e.Cadena, plan));
            salida.WriteLine("EXPLAIN (parte 3): " + explicacion);
            if (plan.Contains("core_autorizacion", StringComparison.Ordinal))
            {
                // core/0013: la consulta de excepciones usa el índice por (empresa, sucursal, solicitada_en, id), no el de estado.
                Assert.Contains("ix_core_autorizacion_empresa_id_sucursal_id_solicitada_en", explicacion, StringComparison.Ordinal);
            }
        }

        var peor = new Dictionary<string, double>();
        var fallas = new List<string>();
        var mes = "desde=2024-06-01&hasta=2024-06-30";
        var consultas = new[]
        {
            "ventas", "ventas&agrupar=vendedor", "ventas&agrupar=producto", "ventas&agrupar=marca", "ventas&agrupar=categoria", "descuentos", "descuentos-autorizados", "devoluciones", "mas-vendidos", "vendedores",
            "margenes", "margenes&agrupar=marca", "margenes&agrupar=categoria", "ventas-bajo-margen", "excepciones",
        };
        foreach (var q in consultas)
        {
            var ruta = q.Split('&', 2);
            var reloj = Stopwatch.StartNew();
            var r = await e.ObtenerAsync($"/api/v1/rep/{ruta[0]}?{mes}{(ruta.Length > 1 ? "&" + ruta[1] : string.Empty)}", ruta[0] is "margenes" or "ventas-bajo-margen" or "excepciones" ? margenes : c.Reportero);
            reloj.Stop();
            peor[q] = reloj.Elapsed.TotalSeconds;
            if (r.Estado != HttpStatusCode.OK)
            {
                fallas.Add(q + ": " + r.Texto);
            }

            salida.WriteLine($"{q}: {reloj.Elapsed.TotalSeconds:0.00} s");
        }

        Assert.Empty(fallas);
        foreach (var (q, t) in peor)
        {
            // Con 200,000 documentos cada reporte de un mes baja de 2 s (IT-056 parte 3); con un millón, 10 s (NFR-REN-06).
            var tope = documentos <= 200_000 ? 2.0 : 10.0;
            Assert.True(t <= tope, $"{q} tardó {t:0.00} s (tope {tope:0} s). Todos: " + string.Join("; ", peor.Select(x => $"{x.Key} {x.Value:0.00}")));
        }

        // Venta de mostrador simultánea: cada venta sola, y mientras se generan los reportes del mes.
        async Task<double> VenderAsync()
        {
            var reloj = Stopwatch.StartNew();
            _ = await c.M.VenderAsync([new LineaDePrueba(c.P2, 1)]);
            return reloj.Elapsed.TotalMilliseconds;
        }

        var solas = new List<double>();
        for (var i = 0; i < 3; i++)
        {
            solas.Add(await VenderAsync());
        }

        using var fin = new CancellationTokenSource();
        var carga = Task.Run(async () =>
        {
            while (!fin.IsCancellationRequested)
            {
                _ = await e.ObtenerAsync($"/api/v1/rep/ventas?{mes}&agrupar=producto", c.Reportero);
                _ = await e.ObtenerAsync($"/api/v1/rep/mas-vendidos?{mes}", c.Reportero);
            }
        });
        var simultaneas = new List<double>();
        for (var i = 0; i < 3; i++)
        {
            simultaneas.Add(await VenderAsync());
        }

        await fin.CancelAsync();
        await carga;
        salida.WriteLine($"Venta sola: {string.Join(", ", solas.Select(x => x.ToString("0", CultureInfo.InvariantCulture)))} ms; con reportes en marcha: {string.Join(", ", simultaneas.Select(x => x.ToString("0", CultureInfo.InvariantCulture)))} ms");
        using (var proceso = Process.GetCurrentProcess())
        {
            salida.WriteLine($"Memoria del proceso: pico {proceso.PeakWorkingSet64 / 1_048_576} MB; montón administrado {GC.GetTotalMemory(false) / 1_048_576} MB; recolecciones gen2 {GC.CollectionCount(2)}");
        }

        Assert.True(simultaneas.Max() < 5_000, $"La venta simultánea tardó {simultaneas.Max():0} ms");
    }
}
