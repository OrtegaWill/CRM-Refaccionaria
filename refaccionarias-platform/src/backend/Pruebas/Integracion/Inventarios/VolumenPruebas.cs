using System.Diagnostics;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Volumen (IT-031 criterio 7, SPEC-INV-001 §11, NFR-REN-04): 50 000 productos y 1 000 000 de movimientos; el kardex y las existencias responden en menos de un segundo.
/// Se mide una vez en local: solo corre con <c>PLATAFORMA_VOLUMEN_INV=1</c> (la carga tarda minutos y la CI no la necesita). Los datos son ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Productos = 50_000;
    private const int Movimientos = 1_000_000;
    private const int Repeticiones = 15;

    [Fact(Timeout = 900_000)]
    public async Task NFR_REN_04_el_kardex_y_las_existencias_responden_en_menos_de_un_segundo_con_un_millon_de_movimientos()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_INV") != "1")
        {
            return;
        }

        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var guardia = Stopwatch.StartNew();

        // 50 000 productos que manejan existencias, con un identificador y un código por número.
        await e.EjecutarAsync("SET SESSION cte_max_recursion_depth = 2000000");
        await e.EjecutarAsync(
            "CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync(
            "INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b");
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'producto', CONCAT('VOL-', LPAD(i, 6, '0')), CONCAT('Producto de volumen ', i), UUID_TO_BIN('{unidad}'), 1, 'activo', UTC_TIMESTAMP(3) FROM numeros_prueba WHERE i <= {Productos}");
        salida.WriteLine($"Productos: {guardia.Elapsed.TotalSeconds:0.0} s");

        // Un millón de movimientos: veinte entradas por producto, con su existencia resultante, y un saldo por producto.
        await e.EjecutarAsync(
            "CREATE TABLE productos_prueba (n INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL)");
        await e.EjecutarAsync("INSERT INTO productos_prueba (n, id) SELECT ROW_NUMBER() OVER (ORDER BY codigo), id FROM cat_concepto WHERE codigo LIKE 'VOL-%'");
        for (var desde = 1; desde <= Movimientos; desde += 100_000)
        {
            await e.EjecutarAsync(
                "SET unique_checks = 0; SET foreign_key_checks = 0; INSERT INTO inv_movimiento (id, empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, existencia_resultante, costo_promedio_resultante, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID(), 1), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), p.id, UUID_TO_BIN('{almacen}'), 'entrada_compra', 1, 1, 10, 'vol.carga', UUID_TO_BIN(UUID(), 1), UUID_TO_BIN(UUID(), 1), ((m.i - 1) DIV {Productos}) + 1, 10, DATE_ADD('2026-01-01', INTERVAL m.i MINUTE) "
                + $"FROM numeros_prueba m JOIN productos_prueba p ON p.n = ((m.i - 1) MOD {Productos}) + 1 WHERE m.i BETWEEN {desde} AND {desde + 99_999}");
        }

        await e.EjecutarAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), p.id, UUID_TO_BIN('{almacen}'), {Movimientos / Productos}, 0, 0, UTC_TIMESTAMP(3) FROM productos_prueba p");
        await e.EjecutarAsync(
            "INSERT INTO inv_costo (id, empresa_id, sucursal_id, concepto_id, costo_promedio, actualizado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), p.id, 10, UTC_TIMESTAMP(3) FROM productos_prueba p");
        await e.EjecutarAsync("ANALYZE TABLE inv_movimiento, inv_saldo, inv_costo, cat_concepto");
        salida.WriteLine($"Carga completa: {guardia.Elapsed.TotalSeconds:0.0} s; movimientos: {await e.ContarAsync("inv_movimiento")}; saldos: {await e.ContarAsync("inv_saldo")}");
        Assert.Equal(Movimientos, await e.ContarAsync("inv_movimiento"));

        var producto = await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(id)) FROM cat_concepto WHERE codigo = 'VOL-025000'");
        var peor = new Dictionary<string, double>();

        async Task Medir(string nombre, string ruta, bool pagina = true)
        {
            var tiempos = new List<double>();
            for (var i = 0; i < Repeticiones; i++)
            {
                var reloj = Stopwatch.StartNew();
                var r = await e.ObtenerAsync(ruta, admin);
                reloj.Stop();
                Assert.Equal(HttpStatusCode.OK, r.Estado);
                if (pagina)
                {
                    Assert.True(r.Cuerpo.GetProperty("datos").GetArrayLength() > 0);
                }

                tiempos.Add(reloj.Elapsed.TotalMilliseconds);
            }

            tiempos.Sort();
            peor[nombre] = tiempos[^1];
            salida.WriteLine($"{nombre}: mediana {tiempos[tiempos.Count / 2]:0} ms, peor {tiempos[^1]:0} ms ({Repeticiones} corridas)");
        }

        await Medir("Existencias (página de 50)", "/api/v1/inv/saldos?pagina=1&tamano=50");
        await Medir("Existencias de un producto", $"/api/v1/inv/saldos?conceptoId={producto}&almacenId={almacen}");
        await Medir("Existencias con búsqueda por código", "/api/v1/inv/saldos?q=VOL-0250&tamano=50");
        await Medir("Existencias, página lejana", "/api/v1/inv/saldos?pagina=900&tamano=50");
        await Medir("Kardex de un producto", $"/api/v1/inv/movimientos?conceptoId={producto}&almacenId={almacen}&tamano=50");
        await Medir("Kardex, de lo más reciente", $"/api/v1/inv/movimientos?conceptoId={producto}&almacenId={almacen}&orden=-creadoEn&tamano=50");
        await Medir("Kardex con rango de fechas", $"/api/v1/inv/movimientos?conceptoId={producto}&almacenId={almacen}&desde=2026-01-02&hasta=2026-12-31&tamano=50");

        // Lo que no exige el criterio, pero conviene saber: valuación a la fecha y productos sin movimiento.
        var valuacion = Stopwatch.StartNew();
        var v = await e.ObtenerAsync($"/api/v1/inv/valuacion?fecha={Uri.EscapeDataString(e.Reloj.Ahora.ToString("O"))}&tamano=50", admin);
        salida.WriteLine($"Valuación (50 000 productos): {valuacion.Elapsed.TotalMilliseconds:0} ms, estado {(int)v.Estado}");
        var sinMovimiento = Stopwatch.StartNew();
        var s = await e.ObtenerAsync("/api/v1/inv/sin-movimiento?dias=30&tamano=50", admin);
        salida.WriteLine($"Sin movimiento: {sinMovimiento.Elapsed.TotalMilliseconds:0} ms, estado {(int)s.Estado}");

        Assert.All(peor, p => Assert.True(p.Value < 1000, $"{p.Key} tardó {p.Value:0} ms"));
    }
}
