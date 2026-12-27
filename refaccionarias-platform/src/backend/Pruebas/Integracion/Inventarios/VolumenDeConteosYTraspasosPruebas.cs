using System.Diagnostics;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Un <c>Fact</c> que sale como omitido si no se pide la medición con <c>PLATAFORMA_VOLUMEN_INV=1</c>.</summary>
public sealed class PruebaDeVolumenDeInventarioAttribute : FactAttribute
{
    public PruebaDeVolumenDeInventarioAttribute()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_INV") != "1")
        {
            Skip = "Medición de volumen: solo con PLATAFORMA_VOLUMEN_INV=1.";
        }
    }
}

/// <summary>
/// IT-1041 (SPEC-INV-002 §5, BR-INV-001): volumen del conteo físico completo. Supuesto técnico ficticio, no requisito: 50 000 productos, 200 000 movimientos previos y
/// 30 000 líneas de conteo. Estado: detenida en la comprobación de planes por un defecto de producto (ver la ficha); faltan el resto del conteo y los traspasos.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeConteosYTraspasosPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Productos = 50_000;
    private const int ConSaldo = 30_000;
    private const int Movimientos = 200_000;
    private const int Lote = 500;
    private const int TopeDeFilasDeFilesort = 1_000;

    [PruebaDeVolumenDeInventario(Timeout = 600_000)]
    public async Task BR_INV_001_el_conteo_completo_de_treinta_mil_lineas_no_ordena_mas_de_mil_filas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        await e.SerieAsync(admin, "inv.conteo");
        var guardia = Stopwatch.StartNew();
        await CargarAsync(e, almacen, unidad);
        salida.WriteLine($"Carga: {guardia.Elapsed.TotalSeconds:0.0} s");

        var reloj = Stopwatch.StartNew();
        var abre = await e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = almacen, tipo = "completo" });
        Assert.True(abre.Estado == HttpStatusCode.Created, abre.Texto);
        salida.WriteLine($"Abrir ({ConSaldo} líneas): {reloj.Elapsed.TotalMilliseconds:0} ms");
        var id = abre.Propiedad("id")!;

        var version = abre.Cuerpo.GetProperty("version").GetInt32();
        var ordenes = new List<int>();
        for (var lote = 0; lote < 3; lote++)
        {
            var lineas = await LoteAsync(e, lote);
            var antes = await LeidasAsync(e);
            reloj = Stopwatch.StartNew();
            var n = await OrdenesDeLaPeticion.ContarAsync(e.Cadena, async () =>
            {
                var r = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", admin, new { version, lineas });
                Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
                version = r.Cuerpo.GetProperty("version").GetInt32();
            });
            ordenes.Add(n);
            salida.WriteLine($"Captura lote {lote + 1} ({Lote} líneas): {reloj.Elapsed.TotalMilliseconds:0} ms, {n} órdenes, {await LeidasAsync(e) - antes} filas leídas");
        }

        reloj = Stopwatch.StartNew();
        var pagina = await e.ObtenerAsync($"/api/v1/inv/conteos/{id}?pagina=300&tamano=50", admin);
        Assert.True(pagina.Estado == HttpStatusCode.OK, pagina.Texto);
        salida.WriteLine($"GET página 300 de 50: {reloj.Elapsed.TotalMilliseconds:0} ms");

        // Las mismas consultas que arma Inventarios.Aplicacion/Conteos.cs (GET, cerrar y autorizar), con sus filtros.
        var filtro = $"conteo_id = UUID_TO_BIN('{id}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        const string Columnas = "id, concepto_id, ubicacion_id, cantidad_contada, no_contado, existencia_foto, movimientos_durante, diferencia, contado_por";
        var problemas = new List<string>();
        foreach (var (nombre, sql) in new[]
        {
            ("Conteos.cs:105 (GET, página)", $"SELECT {Columnas} FROM inv_conteo_linea WHERE {filtro} ORDER BY creado_en, id LIMIT 50 OFFSET 14950"),
            ("Conteos.cs:410 (captura, bloqueo de líneas)", $"SELECT {Columnas} FROM inv_conteo_linea WHERE {filtro}"),
            ("Conteos.cs:546 y 666 (cerrar y autorizar)", $"SELECT {Columnas} FROM inv_conteo_linea WHERE {filtro} ORDER BY creado_en, id"),
        })
        {
            var plan = await e.ConsultarEscalarAsync<string>("EXPLAIN ANALYZE " + sql);
            salida.WriteLine(nombre + Environment.NewLine + plan);
            var ordenadas = plan.Split('\n').Where(l => l.Contains("Sort:", StringComparison.Ordinal)).ToList();
            if (ordenadas.Count > 0 && await e.ContarAsync("inv_conteo_linea", filtro) > TopeDeFilasDeFilesort)
            {
                problemas.Add($"{nombre}: ordena (filesort) {await e.ContarAsync("inv_conteo_linea", filtro)} líneas");
            }
        }

        Assert.Single(ordenes.Distinct());
        Assert.Empty(problemas);
    }

    private static Task<long> LeidasAsync(EscenarioDeSesion e) =>
        e.ConsultarEscalarAsync<long>("SELECT CAST(SUM(VARIABLE_VALUE) AS SIGNED) FROM performance_schema.global_status WHERE VARIABLE_NAME LIKE 'Handler_read%'");

    private static async Task<object[]> LoteAsync(EscenarioDeSesion e, int lote)
    {
        var ids = await e.ConsultarEscalarAsync<string>(
            $"SELECT /*+ SET_VAR(group_concat_max_len = 1000000) */ GROUP_CONCAT(BIN_TO_UUID(id)) FROM productos_prueba WHERE n BETWEEN {(lote * Lote) + 1} AND {(lote + 1) * Lote}");
        return [.. ids.Split(',').Select((c, i) => (object)new { conceptoId = c, cantidad = (decimal)(i % 9) })];
    }

    private static async Task CargarAsync(EscenarioDeSesion e, string almacen, string unidad)
    {
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync(
            "INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE b.i <= 200");
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), {empresa}, 'producto', CONCAT('VOL-', LPAD(i, 6, '0')), CONCAT('Producto de volumen ', i), UUID_TO_BIN('{unidad}'), 1, 'activo', UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Productos}");
        await e.EjecutarAsync("CREATE TABLE productos_prueba (n INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL)");
        await e.EjecutarAsync("INSERT INTO productos_prueba (n, id) SELECT ROW_NUMBER() OVER (ORDER BY codigo), id FROM cat_concepto WHERE codigo LIKE 'VOL-%'");
        await e.EjecutarAsync(
            "SET unique_checks = 0; SET foreign_key_checks = 0; INSERT INTO inv_movimiento (id, empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, existencia_resultante, costo_promedio_resultante, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, {sucursal}, p.id, UUID_TO_BIN('{almacen}'), 'entrada_compra', 1, 1, 10, 'vol.carga', UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1), ((m.i - 1) DIV {ConSaldo}) + 1, 10, DATE_ADD('2026-01-01', INTERVAL m.i SECOND) "
            + $"FROM numeros_prueba m JOIN productos_prueba p ON p.n = ((m.i - 1) MOD {ConSaldo}) + 1 WHERE m.i <= {Movimientos}");
        await e.EjecutarAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), {empresa}, {sucursal}, concepto_id, almacen_id, SUM(sentido * cantidad), 0, 0, UTC_TIMESTAMP(3) FROM inv_movimiento GROUP BY concepto_id, almacen_id");
        await e.EjecutarAsync(
            "INSERT INTO inv_costo (id, empresa_id, sucursal_id, concepto_id, costo_promedio, actualizado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), {empresa}, {sucursal}, id, 10, UTC_TIMESTAMP(3) FROM productos_prueba WHERE n <= {ConSaldo}");
        await e.EjecutarAsync("ANALYZE TABLE inv_movimiento, inv_saldo, inv_costo, cat_concepto");
        Assert.Equal(Movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(ConSaldo, await e.ContarAsync("inv_saldo"));
    }
}
