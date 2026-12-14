using System.Diagnostics;
using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-050 parte 3: con 100,000 documentos pagados, una décima parte devuelta, la lista y el detalle de devoluciones y los pagos reembolsables responden en menos de 1 segundo y usan índices.
/// La carga tarda minutos: solo corre con <c>PLATAFORMA_VOLUMEN_VEN=1</c> (fuera de la CI) y se mide una vez en local. Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeCorreccionesPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Documentos = 100_000;
    private const int Repeticiones = 7;

    private static async Task<List<(string Tabla, string Tipo)>> ExplainAsync(string cadena, string consulta)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var orden = new MySqlCommand("EXPLAIN " + consulta, conexion);
        await using var lector = await orden.ExecuteReaderAsync();
        var filas = new List<(string, string)>();
        while (await lector.ReadAsync())
        {
            filas.Add((lector.GetString(lector.GetOrdinal("table")), lector.IsDBNull(lector.GetOrdinal("type")) ? string.Empty : lector.GetString(lector.GetOrdinal("type"))));
        }

        return filas;
    }

    [Fact(Timeout = 1_500_000)]
    public async Task NFR_REN_con_cien_mil_documentos_la_lista_y_el_detalle_de_devoluciones_y_los_pagos_reembolsables_tardan_menos_de_un_segundo()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_VEN") != "1")
        {
            return;
        }

        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var atiende = await e.ConPermisosAsync("atiende", [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(["ven.venta.cancelar", "ven.devolucion.registrar"]).Distinct()]);
        var turno = await m.TurnoAbiertoAsync(atiende, m.Caja1, 100m);
        var motivo = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'V1', 'Motivo V1', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        var cliente = await e.ClienteAsync(m.T, "Cliente Ficticio de Volumen");
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        var guardia = Stopwatch.StartNew();

        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL, linea BINARY(16) NOT NULL, pago BINARY(16) NOT NULL, dev BINARY(16) NOT NULL)");
        await e.EjecutarAsync(
            $"INSERT INTO numeros_prueba (i, id, linea, pago, dev) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) "
            + $"SELECT a.i + (b.i - 1) * 1000, UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1) FROM n a CROSS JOIN n b WHERE b.i <= {Documentos / 1000}");
        const string Sin = "SET unique_checks = 0; SET foreign_key_checks = 0; ";
        await e.EjecutarAsync(
            Sin + "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, importe_pagado, "
            + $"saldo_por_pagar, fecha_local, huella, creado_en) SELECT n.id, {empresa}, {sucursal}, 'VOL-', n.i, CONCAT('VOL-', LPAD(n.i, 7, '0')), UUID_TO_BIN('{cliente}'), 'Cliente Ficticio de Volumen', "
            + "(SELECT id FROM core_usuario WHERE nombre_acceso = 'admin'), 'USD', 1, 100, 0, 16, 116, 116, 0, '2026-01-01', REPEAT('a', 64), DATE_ADD('2025-01-01', INTERVAL n.i * 30 SECOND) FROM numeros_prueba n");
        await e.EjecutarAsync(
            Sin + "INSERT INTO ven_documento_linea (id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, cantidad_devuelta, lista_precio_id, "
            + $"precio_lista, precio_aplicado, base, importe, costo_unitario, almacen_id, creado_en) SELECT n.linea, {empresa}, {sucursal}, n.id, 1, UUID_TO_BIN('{m.Producto}'), 'producto', 'VOL-0', 'Artículo de volumen', "
            + $"'PZA', 'Pieza', 1, IF(n.i MOD 10 = 0, 1, 0), UUID_TO_BIN('{m.T.Lista}'), 116, 116, 100, 116, 10, UUID_TO_BIN('{m.T.Almacen}'), DATE_ADD('2025-01-01', INTERVAL n.i * 30 SECOND) FROM numeros_prueba n");
        await e.EjecutarAsync(
            Sin + "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, estado, pagado_tipo, pagado_id, creado_en) "
            + $"SELECT n.pago, {empresa}, {sucursal}, UUID_TO_BIN('{turno}'), 'efectivo', 116, 'confirmado', 'ven.documento', n.id, DATE_ADD('2025-01-01', INTERVAL n.i * 30 SECOND) FROM numeros_prueba n");
        await e.EjecutarAsync(
            Sin + "INSERT INTO ven_devolucion (id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_caja, importe_reembolsado, creado_en) "
            + $"SELECT n.dev, {empresa}, {sucursal}, n.id, 'VD-', n.i, CONCAT('VD-', LPAD(n.i, 7, '0')), 'reembolso', UUID_TO_BIN('{motivo}'), 116, 116, 116, DATE_ADD('2025-01-02', INTERVAL n.i * 30 SECOND) FROM numeros_prueba n WHERE n.i MOD 10 = 0");
        await e.EjecutarAsync(
            Sin + "INSERT INTO ven_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, documento_id, linea_id, numero, concepto_id, cantidad, importe, base, destino, almacen_id, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, {sucursal}, n.dev, n.id, n.linea, 1, UUID_TO_BIN('{m.Producto}'), 1, 116, 100, 'noReingresa', NULL, DATE_ADD('2025-01-02', INTERVAL n.i * 30 SECOND) FROM numeros_prueba n WHERE n.i MOD 10 = 0");
        await e.EjecutarAsync(
            Sin + "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, estado, pagado_tipo, pagado_id, compensa_a_id, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, {sucursal}, UUID_TO_BIN('{turno}'), 'efectivo', -116, 'confirmado', 'ven.documento', n.id, n.pago, DATE_ADD('2025-01-02', INTERVAL n.i * 30 SECOND) FROM numeros_prueba n WHERE n.i MOD 10 = 0");
        await e.EjecutarAsync("ANALYZE TABLE ven_documento, ven_documento_linea, ven_devolucion, ven_devolucion_linea, pos_pago");
        salida.WriteLine($"Carga: {guardia.Elapsed.TotalSeconds:0.0} s; documentos: {await e.ContarAsync("ven_documento")}; devoluciones: {await e.ContarAsync("ven_devolucion")}; pagos: {await e.ContarAsync("pos_pago")}");
        Assert.Equal(Documentos, await e.ContarAsync("ven_documento"));

        var devolucion = await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(id)) FROM ven_devolucion WHERE folio_numero = 50000");
        var documento = await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(documento_id)) FROM ven_devolucion WHERE folio_numero = 50000");

        var peor = new Dictionary<string, double>();

        async Task Medir(string nombre, Func<Task<RespuestaHttp>> peticion)
        {
            var tiempos = new List<double>();
            for (var i = 0; i < Repeticiones; i++)
            {
                var reloj = Stopwatch.StartNew();
                var r = await peticion();
                reloj.Stop();
                Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
                tiempos.Add(reloj.Elapsed.TotalMilliseconds);
            }

            tiempos.Sort();
            peor[nombre] = tiempos[^1];
            salida.WriteLine($"{nombre}: mediana {tiempos[tiempos.Count / 2]:0} ms, peor {tiempos[^1]:0} ms ({Repeticiones} corridas)");
        }

        await Medir("Devoluciones, primera página", () => e.ObtenerAsync("/api/v1/ven/devoluciones?tamano=50", atiende));
        await Medir("Devoluciones, página lejana", () => e.ObtenerAsync("/api/v1/ven/devoluciones?pagina=150&tamano=50", atiende));
        await Medir("Devoluciones de un documento", () => e.ObtenerAsync($"/api/v1/ven/devoluciones?documentoId={documento}", atiende));
        await Medir("Devoluciones por folio", () => e.ObtenerAsync("/api/v1/ven/devoluciones?folio=VD-0050000", atiende));
        await Medir("Devoluciones de un rango de fechas", () => e.ObtenerAsync("/api/v1/ven/devoluciones?desde=2025-01-02&hasta=2025-01-03&tamano=50", atiende));
        await Medir("Detalle de una devolución", () => e.ObtenerAsync($"/api/v1/ven/devoluciones/{devolucion}", atiende));
        await Medir("Pagos reembolsables de un documento", () => e.ObtenerAsync($"/api/v1/pos/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId={documento}", atiende));

        // EXPLAIN de lo que cada consulta toca por documento o por devolución: ninguna lee una tabla grande completa.
        var documentoBin = $"UUID_TO_BIN('{documento}')";
        var devolucionBin = $"UUID_TO_BIN('{devolucion}')";
        var consultas = new[]
        {
            $"SELECT d.id FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id WHERE d.empresa_id = {empresa} AND d.sucursal_id = {sucursal} AND d.documento_id = {documentoBin} ORDER BY d.creado_en DESC, d.id DESC LIMIT 50",
            $"SELECT d.id FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id WHERE d.empresa_id = {empresa} AND d.sucursal_id = {sucursal} ORDER BY d.creado_en DESC, d.id DESC LIMIT 50",
            $"SELECT COUNT(*) = 0 FROM ven_documento_linea x WHERE x.documento_id = {documentoBin} AND x.cantidad_devuelta < x.cantidad",
            $"SELECT devolucion_id FROM ven_devolucion_linea WHERE devolucion_id IN ({devolucionBin}) AND empresa_id = {empresa} AND sucursal_id = {sucursal} ORDER BY devolucion_id, numero, id",
            $"SELECT c.compensa_a_id, SUM(-c.importe) FROM pos_pago c JOIN pos_pago o ON o.id = c.compensa_a_id WHERE o.pagado_tipo = 'ven.documento' AND o.pagado_id = {documentoBin} AND c.importe < 0 AND c.empresa_id = {empresa} AND c.sucursal_id = {sucursal} GROUP BY c.compensa_a_id",
            $"SELECT id FROM pos_pago WHERE pagado_tipo = 'ven.documento' AND pagado_id = {documentoBin}",
        };
        foreach (var consulta in consultas)
        {
            var plan = await ExplainAsync(e.Cadena, consulta);
            salida.WriteLine(string.Join(", ", plan.Select(p => $"{p.Tabla}:{p.Tipo}")) + " <- " + consulta[..60]);
            Assert.DoesNotContain(plan, p => p.Tipo == "ALL" && p.Tabla is "ven_documento" or "ven_documento_linea" or "ven_devolucion_linea" or "pos_pago");
        }

        foreach (var (nombre, ms) in peor)
        {
            Assert.True(ms < 1000, $"{nombre} tardó {ms.ToString("0", CultureInfo.InvariantCulture)} ms");
        }
    }
}
