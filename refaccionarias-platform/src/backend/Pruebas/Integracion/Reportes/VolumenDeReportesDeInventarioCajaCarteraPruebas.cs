using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 2, SPEC-REP-001 §6.1 punto 5: 200,000 pagos, 1,000,000 de movimientos, 50,000 productos con saldo y 20,000 documentos por cobrar; cada reporte de inventario, caja y cartera responde en menos de
/// 10 s (NFR-REN-06; existencias a una fecha incluida) y los índices se miran con datos y sin forzarlos. Solo corre con <c>PLATAFORMA_VOLUMEN_REP=1</c> (fuera de la CI); <c>PLATAFORMA_VOLUMEN_REP_ESCALA</c> (1 por omisión) la reduce
/// dividiendo las cantidades. Los datos se clonan de filas reales del conjunto completo; son ficticios.
/// </summary>
public sealed partial class ConjuntoCompletoDeCajaCarteraEInventarioPruebas
{
    private static async Task ClonarAsync(EscenarioDeSesion e, string tabla, string plantilla, int total, IReadOnlyDictionary<string, string> sobre, params string[] omitir)
    {
        var columnas = (await e.ConsultarEscalarAsync<string>($"SELECT GROUP_CONCAT(column_name ORDER BY ordinal_position) FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = '{tabla}' AND extra NOT LIKE '%GENERATED%'")).Split(',').Where(c => !omitir.Contains(c)).ToList();
        var lista = string.Join(", ", columnas);
        var expresiones = string.Join(", ", columnas.Select(c => sobre.TryGetValue(c, out var x) ? x : "x." + c));
        for (var desde = 1; desde <= total; desde += 25_000)
        {
            var hasta = Math.Min(desde + 24_999, total);
            await e.EjecutarAsync(
                $"SET unique_checks = 0; SET foreign_key_checks = 0; INSERT INTO {tabla} ({lista}) SELECT {expresiones} FROM (SELECT * FROM {tabla} WHERE {plantilla} LIMIT 1) x CROSS JOIN numeros_prueba n WHERE n.i BETWEEN {desde} AND {hasta}");
        }
    }

    private static string Id(string prefijo, string numero) => $"UNHEX(MD5(CONCAT('{prefijo}', {numero})))";

    [Fact(Timeout = 3_000_000)]
    public async Task NFR_REN_06_con_volumen_cada_reporte_de_inventario_caja_y_cartera_tarda_menos_de_10_segundos_y_los_indices_se_usan_sin_forzarlos()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_REP") != "1")
        {
            return;
        }

        var escala = int.Parse(Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_REP_ESCALA") ?? "1", CultureInfo.InvariantCulture);
        int pagos = 200_000 / escala, movimientos = 1_000_000 / escala, productos = 50_000 / escala, porCobrar = 20_000 / escala, turnos = 2_000 / escala, clientes = 2_000 / escala;
        var w = await MundoAsync();
        using var marco = w.M;
        var e = w.E;
        var guardia = Stopwatch.StartNew();
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync($"INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE a.i + (b.i - 1) * 1000 <= {Math.Max(movimientos, 1)}");
        string Dia(string n, int ciclo) => $"DATE_ADD(DATE_ADD('2025-01-01', INTERVAL ({n} MOD {ciclo}) DAY), INTERVAL ({n} MOD 43200) SECOND)";

        // Catálogo y saldos: 50,000 productos con existencia, saldo y costo.
        await ClonarAsync(e, "cat_concepto", "codigo = 'REP-X'", productos, new Dictionary<string, string> { ["id"] = Id("p", "n.i"), ["codigo"] = "CONCAT('VOL-', LPAD(n.i, 6, '0'))", ["nombre"] = "CONCAT('Artículo de volumen ', n.i)" });
        var pid = $"{Id("p", "n.i")}";
        await ClonarAsync(e, "inv_saldo", $"concepto_id = UUID_TO_BIN('{w.Producto}')", productos, new Dictionary<string, string> { ["id"] = Id("s", "n.i"), ["concepto_id"] = pid, ["existencia"] = "1 + (n.i MOD 37)", ["reservado"] = "0", ["en_transito"] = "0" });
        await ClonarAsync(e, "inv_costo", $"concepto_id = UUID_TO_BIN('{w.Producto}')", productos, new Dictionary<string, string> { ["id"] = Id("k", "n.i"), ["concepto_id"] = pid });
        var movimientoId = $"UNHEX(MD5(CONCAT('o', n.i)))";
        await ClonarAsync(
            e, "inv_movimiento", $"concepto_id = UUID_TO_BIN('{w.Producto}') AND tipo = 'salida_venta'", movimientos,
            new Dictionary<string, string>
            {
                ["id"] = Id("m", "n.i"),
                ["concepto_id"] = Id("p", $"(1 + n.i MOD {productos})"),
                ["origen_id"] = movimientoId,
                ["origen_linea_id"] = movimientoId,
                ["compensa_a_id"] = "NULL",
                ["creado_en"] = $"DATE_ADD('2024-01-01', INTERVAL n.i * {63_000_000 / movimientos} SECOND)",
                ["existencia_resultante"] = "(n.i MOD 37) + 1",
            },
            "secuencia");

        // Caja: 2,000 turnos cerrados con corte vigente y 200,000 pagos repartidos entre ellos.
        await ClonarAsync(e, "pos_turno", $"id = UUID_TO_BIN('{w.T1}')", turnos, new Dictionary<string, string> { ["id"] = Id("t", "n.i"), ["caja_abierta_id"] = "NULL", ["usuario_abierto_id"] = "NULL", ["abierto_en"] = Dia("n.i", 700) });
        await ClonarAsync(e, "pos_corte", $"turno_id = UUID_TO_BIN('{w.T1}') AND tipo = 'corte' AND estado = 'vigente'", turnos, new Dictionary<string, string> { ["id"] = Id("c", "n.i"), ["turno_id"] = Id("t", "n.i"), ["turno_corte_vigente_id"] = Id("t", "n.i") });
        await ClonarAsync(e, "pos_corte_forma", "forma_pago_id = 'efectivo' AND corte_id IN (SELECT id FROM pos_corte WHERE estado = 'vigente')", turnos, new Dictionary<string, string> { ["id"] = Id("cf", "n.i"), ["corte_id"] = Id("c", "n.i") });
        await ClonarAsync(
            e, "pos_pago", $"turno_id = UUID_TO_BIN('{w.T1}') AND importe > 0 AND forma_pago_id = 'efectivo'", pagos,
            new Dictionary<string, string> { ["id"] = Id("g", "n.i"), ["turno_id"] = Id("t", $"(1 + n.i MOD {turnos})"), ["compensa_a_id"] = "NULL", ["pagado_id"] = Id("h", "n.i"), ["creado_en"] = Dia("n.i", 700) });

        // Cartera: 2,000 clientes y 20,000 documentos por cobrar.
        await ClonarAsync(e, "ter_tercero", $"id = UUID_TO_BIN('{w.C1}')", clientes, new Dictionary<string, string> { ["id"] = Id("q", "n.i"), ["nombre"] = "CONCAT('Cliente de volumen ', n.i)", ["identificador_fiscal_clave"] = "NULL", ["publico_general_clave"] = "NULL" });
        await ClonarAsync(
            e, "fin_documento_cobrar", "saldo > 0", porCobrar,
            new Dictionary<string, string> { ["id"] = Id("f", "n.i"), ["documento_venta_id"] = Id("fv", "n.i"), ["tercero_id"] = Id("q", $"(1 + n.i MOD {clientes})"), ["saldo"] = "10 + (n.i MOD 97) * 1.37", ["vence"] = "DATE_ADD('2026-01-01', INTERVAL (n.i MOD 400) DAY)" });
        await e.EjecutarAsync("ANALYZE TABLE cat_concepto, inv_saldo, inv_costo, inv_movimiento, pos_turno, pos_corte, pos_corte_forma, pos_pago, ter_tercero, fin_documento_cobrar");
        salida.WriteLine($"Carga: {guardia.Elapsed.TotalSeconds:0.0} s; pagos {await e.ContarAsync("pos_pago")}; movimientos {await e.ContarAsync("inv_movimiento")}; saldos {await e.ContarAsync("inv_saldo")}; por cobrar {await e.ContarAsync("fin_documento_cobrar")}");

        // Cada reporte, con el usuario que ve costo y turnos abiertos.
        var consultas = new[]
        {
            "cortes?desde=2025-06-01&hasta=2025-06-30", "cobros?desde=2025-06-01&hasta=2025-06-30", "cobros?desde=2025-06-01&hasta=2025-08-31&agrupar=turno", "cobros?desde=2025-06-01&hasta=2025-06-30&agrupar=dia",
            "ventas?desde=2025-06-01&hasta=2025-06-30&agrupar=caja", "existencias", "existencias?fecha=2025-06-30", "existencias?fecha=2026-06-30&orden=-existencia", "por-agotarse", "sin-movimiento?dias=90",
            "kardex-resumido?desde=2025-06-01&hasta=2025-06-30", "negativos", "reservas", "cartera", "cartera?soloVencidos=true",
        };
        var fallas = new List<string>();
        var lentas = new List<string>();
        foreach (var q in consultas)
        {
            var reloj = Stopwatch.StartNew();
            var r = await e.ObtenerAsync("/api/v1/rep/" + q, w.Auditor);
            reloj.Stop();
            salida.WriteLine($"{q}: {reloj.Elapsed.TotalSeconds:0.00} s");
            if (r.Estado != HttpStatusCode.OK)
            {
                fallas.Add(q + ": " + r.Texto);
            }
            else if (reloj.Elapsed.TotalSeconds >= 10)
            {
                lentas.Add($"{q}: {reloj.Elapsed.TotalSeconds:0.00} s");
            }
        }

        // Índices con datos y sin forzarlos: el optimizador debe elegirlos, con una concepto y un almacén que sí existen.
        var concepto = $"UUID_TO_BIN('{w.Producto}')";
        var almacen = $"UUID_TO_BIN('{w.M.T.Almacen}')";
        var sinUsar = new List<string>();
        foreach (var (indice, _, consulta) in IndicesDeReportesPruebas.Casos)
        {
            var real = Regex.Replace(Regex.Replace(consulta, @"m\.concepto_id = UUID_TO_BIN\('[^']*'\)", "m.concepto_id = " + concepto), @"m\.almacen_id = UUID_TO_BIN\('[^']*'\)", "m.almacen_id = " + almacen);
            var plan = await e.ConsultarEscalarAsync<string>("EXPLAIN FORMAT=JSON " + string.Format(CultureInfo.InvariantCulture, real, string.Empty));
            var clave = Regex.Match(plan, "\"key\": \"([^\"]*)\"").Groups[1].Value;
            salida.WriteLine($"EXPLAIN sin forzar {indice}: key={clave}");
            if (clave != indice)
            {
                sinUsar.Add($"{indice} (eligió {clave})");
            }
        }

        var planCartera = await e.ConsultarEscalarAsync<string>("EXPLAIN FORMAT=JSON " + IndicesDeReportesPruebas.ConsultaDeCartera);
        salida.WriteLine($"EXPLAIN cartera: key={Regex.Match(planCartera, "\"key\": \"([^\"]*)\"").Groups[1].Value}");
        if (!IndicesDeReportesPruebas.UsaUnIndice(planCartera))
        {
            sinUsar.Add("cartera (recorre la tabla completa)");
        }

        Assert.Empty(fallas);
        Assert.Empty(lentas);
        Assert.Empty(sinUsar);
    }
}
