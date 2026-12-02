using System.Text.RegularExpressions;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// BR-INV-001: un movimiento de inventario no se edita ni se borra, se compensa. Sin disparadores en la base (ADR-014 D4), lo sostiene el código: ninguna sentencia SQL de ningún
/// módulo (ni de lo compartido ni del anfitrión) actualiza, borra, trunca ni reemplaza filas de <c>inv_movimiento</c>. El control por privilegios de la cuenta de la aplicación
/// lo lleva el instalador.
/// </summary>
public sealed partial class InmutabilidadDeMovimientosPruebas
{
    [GeneratedRegex(@"\b(UPDATE|DELETE\s+FROM|TRUNCATE(\s+TABLE)?|REPLACE\s+INTO|ALTER\s+TABLE|DROP\s+TABLE)\s+`?inv_movimiento\b", RegexOptions.IgnoreCase)]
    private static partial Regex Prohibido();

    private static IReadOnlyList<string> Violaciones(IEnumerable<(string Archivo, string Texto)> fuentes) =>
        [.. fuentes.Where(f => Prohibido().IsMatch(f.Texto)).Select(f => f.Archivo)];

    [Fact]
    public void BR_INV_001_ningun_sql_del_codigo_actualiza_ni_borra_movimientos()
    {
        var raiz = Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend");
        var fuentes = Directory.EnumerateFiles(raiz, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Pruebas{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(f => (Path.GetRelativePath(raiz, f), File.ReadAllText(f)))
            .ToList();

        Assert.True(fuentes.Count > 100, "La regla debe recorrer el código de todos los módulos.");
        Assert.Contains(fuentes, f => f.Item1.Contains("Inventarios", StringComparison.Ordinal));
        Assert.Empty(Violaciones(fuentes));
    }

    [Theory]
    [InlineData("UPDATE inv_movimiento SET cantidad = 1")]
    [InlineData("delete from inv_movimiento where 1 = 1")]
    [InlineData("DELETE  FROM `inv_movimiento`")]
    [InlineData("TRUNCATE TABLE inv_movimiento")]
    [InlineData("REPLACE INTO inv_movimiento (id) VALUES (1)")]
    public void BR_INV_001_la_regla_detecta_una_sentencia_que_cambia_o_borra_movimientos(string sql)
    {
        Assert.Single(Violaciones([("falso.cs", $"var s = \"{sql}\";")]));
    }

    [Fact]
    public void BR_INV_001_la_regla_no_confunde_otras_tablas_ni_las_lecturas_ni_las_inserciones()
    {
        Assert.Empty(Violaciones([("ok.cs", "\"INSERT INTO inv_movimiento (id) VALUES (1)\" \"SELECT * FROM inv_movimiento\" \"UPDATE inv_movimiento_x SET a = 1\" \"UPDATE inv_saldo SET a = 1\"")]));
    }
}
