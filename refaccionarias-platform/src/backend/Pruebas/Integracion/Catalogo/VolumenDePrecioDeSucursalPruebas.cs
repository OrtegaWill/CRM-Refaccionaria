using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// SPEC-CAT-002 §10 (IT-603): con 50 000 conceptos con precio de empresa y precio de sucursal en 5 sucursales (250 000 registros), resolver el precio de una venta (un lote de 200
/// conceptos) y de una línea suelta tarda menos de un segundo (la meta de SPEC-CAT-001 §10), y lo resuelto es el de la sucursal de la sesión. Datos ficticios; los porcentajes
/// (-10 % y +5 %) son de ejemplo (DP-26).
/// </summary>
public sealed class VolumenDePrecioDeSucursalPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Conceptos = 50_000;
    private const int Lote = 200;

    [Fact(Timeout = 600_000)]
    public async Task SPEC_CAT_002_10_la_resolucion_con_50_000_conceptos_y_5_sucursales_tarda_menos_de_un_segundo()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var politica = await e.ReemplazarAsync("/api/v1/cat/politicas-precio-sucursal", t.Admin, new { listaPrecioId = t.Lista, variacionMinPct = -10m, variacionMaxPct = 5m });
        Assert.True(politica.Estado == HttpStatusCode.OK, politica.Texto);
        var empresa = EscenarioDeSesion.EmpresaId;
        var guardia = Stopwatch.StartNew();

        // Tres sucursales más de la empresa: cinco en total con precio propio.
        var otras = Enumerable.Range(1, 3).Select(i => Guid.Parse($"00000000-0000-7000-8000-0000060300{i:x2}")).ToList();
        await e.EjecutarAsync(
            "INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES "
            + string.Join(", ", otras.Select((s, i) => $"(UUID_TO_BIN('{s}'), UUID_TO_BIN('{empresa}'), 'V{i + 3}', 'Sucursal de volumen {i + 3}', {e.AhoraSql()})")));
        var sucursales = new[] { EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId }.Concat(otras).ToList();

        await e.EjecutarAsync("CREATE TABLE numeros_603 (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync($"SET SESSION cte_max_recursion_depth = 100000; INSERT INTO numeros_603 (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {Conceptos}) SELECT i FROM n");
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), 'producto', CONCAT('V603-', LPAD(i, 6, '0')), CONCAT('Producto de volumen ', i), UUID_TO_BIN('{t.Unidad}'), 1, 'activo', {e.AhoraSql()} FROM numeros_603");
        const string Desde = "DATE_SUB(UTC_TIMESTAMP(3), INTERVAL 400 DAY)";
        await e.EjecutarAsync(
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, id, UUID_TO_BIN('{t.Lista}'), 100.00, {Desde}, 'activo', {e.AhoraSql()} FROM cat_concepto WHERE codigo LIKE 'V603-%'");

        // Cada sucursal con su importe dentro del rango [90.00, 105.00]; en S1 los conceptos pares quedan fuera (80.00) y rige el de la empresa.
        for (var n = 0; n < sucursales.Count; n++)
        {
            var importe = n == 0 ? "IF(CAST(SUBSTRING(codigo, 6) AS UNSIGNED) % 2 = 0, 80.00, 95.00)" : (91 + n).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".00";
            await e.EjecutarAsync(
                "INSERT INTO cat_precio_sucursal (id, empresa_id, sucursal_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, motivo, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), empresa_id, UUID_TO_BIN('{sucursales[n]}'), id, UUID_TO_BIN('{t.Lista}'), {importe}, {Desde}, 'activo', 'Volumen', {e.AhoraSql()} "
                + "FROM cat_concepto WHERE codigo LIKE 'V603-%'");
        }

        await e.EjecutarAsync("DROP TABLE numeros_603");
        await e.EjecutarAsync("ANALYZE TABLE cat_concepto, cat_precio, cat_precio_sucursal");
        Assert.Equal(Conceptos * sucursales.Count, await e.ContarAsync("cat_precio_sucursal"));
        salida.WriteLine($"Carga: {guardia.Elapsed.TotalSeconds:0.0} s");

        var muestra = await e.ConsultarEscalarAsync<string>(
            $"SET SESSION group_concat_max_len = 100000; SELECT GROUP_CONCAT(BIN_TO_UUID(id) ORDER BY codigo SEPARATOR ',') FROM (SELECT id, codigo FROM cat_concepto WHERE codigo LIKE 'V603-%' ORDER BY codigo LIMIT {Lote} OFFSET 24000) m");
        var ids = muestra.Split(',').Select(Guid.Parse).ToList();
        var lista = Guid.Parse(t.Lista);
        var tiempos = new List<double>();
        IReadOnlyDictionary<Guid, CopiaDeLoVendido>? lote = null;
        for (var r = 0; r < 5; r++)
        {
            var resultado = await e.ComoAsync(t.Admin, async s =>
            {
                var reloj = Stopwatch.StartNew();
                var copias = await s.GetRequiredService<IPrecios>().CopiasParaLasLineasAsync(empresa, ids, lista, e.Reloj.Ahora, CancellationToken.None);
                var una = await s.GetRequiredService<IPrecios>().VigenteAsync(empresa, ids[0], lista, e.Reloj.Ahora, CancellationToken.None);
                reloj.Stop();
                tiempos.Add(reloj.Elapsed.TotalMilliseconds);
                Assert.Equal((95.00m, OrigenesDePrecio.Sucursal), (una!.Importe, una.Origen));
                return Plataforma.Compartido.Resultado.Correcto(copias);
            });
            lote = resultado.Valor;
        }

        salida.WriteLine($"Lote de {Lote} más una línea: {string.Join(", ", tiempos.Select(x => x.ToString("0", System.Globalization.CultureInfo.InvariantCulture)))} ms");
        Assert.Equal(Lote, lote!.Count);
        // S1: impares con el de la sucursal (95.00), pares con el de la empresa (80.00 queda fuera de la política).
        Assert.Equal(Lote / 2, lote.Values.Count(c => c.Precio is { Importe: 95.00m, Origen: OrigenesDePrecio.Sucursal }));
        Assert.Equal(Lote / 2, lote.Values.Count(c => c.Precio is { Importe: 100.00m, Origen: OrigenesDePrecio.Empresa }));
        tiempos.Sort();
        Assert.True(tiempos[^2] < 1000, $"La resolución tarda {tiempos[^2]:0} ms (meta: 1 segundo).");
    }
}
