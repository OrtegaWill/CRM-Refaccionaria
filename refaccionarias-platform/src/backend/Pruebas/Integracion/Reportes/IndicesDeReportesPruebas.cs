using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// SPEC-REP-001 §6.1 punto 5 (IT-056 parte 2): los dos índices nuevos sirven a la consulta que los pide. Con el índice (FORCE INDEX) el plan lo usa y, en cobros, se resuelve solo en el índice;
/// sin él (IGNORE INDEX) no. Las tablas están vacías: el optimizador no decide por costos, por eso se fuerza; lo que se prueba es que la consulta puede resolverse en el índice.
/// </summary>
public sealed class IndicesDeReportesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Id => $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";

    private static string Suc => $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";

    /// <summary>Los dos índices y la consulta que cada uno sirve; la prueba de volumen los vuelve a mirar con datos y sin forzarlos.</summary>
    internal static (string Indice, string Tabla, string Consulta)[] Casos => new (string Indice, string Tabla, string Consulta)[]
    {
            ("ix_pos_pago_reportes", "pos_pago p", $"SELECT p.forma_pago_id, COUNT(*), SUM(p.importe), SUM(p.cambio) FROM pos_pago p {{0}} WHERE p.empresa_id = {Id} AND p.sucursal_id = {Suc} AND p.creado_en >= '2026-12-01' AND p.creado_en < '2026-12-02' GROUP BY p.forma_pago_id"),
            ("ix_inv_movimiento_rotacion", "inv_movimiento m", $"SELECT m.creado_en FROM inv_movimiento m {{0}} WHERE m.sucursal_id = {Suc} AND m.concepto_id = {Id} AND m.almacen_id = {Id} AND m.tipo = 'salida_venta' ORDER BY m.creado_en DESC LIMIT 1"),
            ("ix_inv_movimiento_entrada", "inv_movimiento m", $"SELECT m.creado_en FROM inv_movimiento m {{0}} WHERE m.sucursal_id = {Suc} AND m.concepto_id = {Id} AND m.almacen_id = {Id} AND m.sentido = 1 ORDER BY m.creado_en DESC LIMIT 1"),
            };

    /// <summary>Consulta de cartera: no tiene índice propio; debe usar alguno de los existentes y no recorrer la tabla completa.</summary>
    internal static string ConsultaDeCartera => $"SELECT d.tercero_id, COUNT(*), SUM(d.saldo) FROM fin_documento_cobrar d WHERE d.empresa_id = {Id} AND d.sucursal_id = {Suc} AND d.saldo > 0 GROUP BY d.tercero_id";

    /// <summary>Clave y tipo de acceso del plan; la cartera pasa si usa un índice (key no nulo) y el acceso no es ALL.</summary>
    internal static bool UsaUnIndice(string plan)
    {
        var tipo = System.Text.RegularExpressions.Regex.Match(plan, "\"access_type\": \"([^\"]*)\"").Groups[1].Value;
        var clave = System.Text.RegularExpressions.Regex.Match(plan, "\"key\": \"([^\"]*)\"").Groups[1].Value;
        return clave.Length > 0 && tipo != "ALL";
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_los_indices_de_cobros_y_rotacion_resuelven_sus_consultas_y_la_cartera_usa_un_indice()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var casos = Casos;
        var salida = new List<string>();
        foreach (var (indice, _, consulta) in casos)
        {
            var con = await m.E.ConsultarEscalarAsync<string>("EXPLAIN FORMAT=JSON " + string.Format(System.Globalization.CultureInfo.InvariantCulture, consulta, $"FORCE INDEX ({indice})"));
            var sin = await m.E.ConsultarEscalarAsync<string>("EXPLAIN FORMAT=JSON " + string.Format(System.Globalization.CultureInfo.InvariantCulture, consulta, $"IGNORE INDEX ({indice})"));
            salida.Add($"{indice}: con índice -> {Resumen(con)} | sin índice -> {Resumen(sin)}");
            Assert.Contains($"\"key\": \"{indice}\"", con, StringComparison.Ordinal);
            Assert.DoesNotContain($"\"key\": \"{indice}\"", sin, StringComparison.Ordinal);
            if (indice == "ix_pos_pago_reportes")
            {
                Assert.Contains("\"using_index\": true", con, StringComparison.Ordinal);
                Assert.DoesNotContain("\"using_index\": true", sin, StringComparison.Ordinal);
            }
        }

        var cartera = await m.E.ConsultarEscalarAsync<string>("EXPLAIN FORMAT=JSON " + ConsultaDeCartera);
        salida.Add($"cartera: {Resumen(cartera)}");
        Assert.True(UsaUnIndice(cartera), "AC-REP-001: la cartera debe usar un índice y no recorrer la tabla: " + Resumen(cartera));

        Directory.CreateDirectory("/tmp/claude-0/it056b");
        await File.WriteAllLinesAsync("/tmp/claude-0/it056b/explain.txt", salida);
    }

    private static string Resumen(string json)
    {
        string Campo(string nombre) => System.Text.RegularExpressions.Regex.Match(json, $"\"{nombre}\": (\"[^\"]*\"|true|false|[0-9.]+)").Groups[1].Value;
        return $"access_type={Campo("access_type")} key={Campo("key")} using_index={Campo("using_index")}";
    }
}
