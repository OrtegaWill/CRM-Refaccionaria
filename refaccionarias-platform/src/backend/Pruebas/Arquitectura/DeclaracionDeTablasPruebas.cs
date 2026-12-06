using System.Text.RegularExpressions;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Datos;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// IT-055 (modelo-fisico.md §6, BR-INV-001, BR-CORE-003): cada módulo declara sus tablas y lo que la cuenta de operar puede hacer en ellas. La declaración debe
/// coincidir con las tablas de <c>database/migrations</c> (ni falta ni sobra) y con el SQL del código (nada que el código use sin declarar, nada declarado de más).
/// </summary>
public sealed partial class DeclaracionDeTablasPruebas : IDisposable
{
    private readonly string _raizTemporal = Directory.CreateTempSubdirectory("tablas-").FullName;

    public void Dispose() => Directory.Delete(_raizTemporal, recursive: true);

    private static string RaizBackend => Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend");

    private static string Migraciones => Path.Combine(ReglasArquitectura.RaizDePlataforma(), "database", "migrations");

    [GeneratedRegex(@"CREATE\s+TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?`?([a-z]{2,4}_[a-z0-9_]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CreaTabla();

    [GeneratedRegex(@"\b(INSERT\s+(?:IGNORE\s+)?INTO|UPDATE|DELETE\s+FROM)\s+`?([a-z]{2,4}_[a-z0-9_]+)", RegexOptions.IgnoreCase)]
    private static partial Regex Sentencia();

    private static IEnumerable<string> CodigoFuente() =>
        new[] { "Modulos", "Compartido", "Anfitrion.Sucursal" }
            .SelectMany(c => Directory.EnumerateFiles(Path.Combine(RaizBackend, c), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    /// <summary>Lo que el SQL escrito a mano en el código hace con cada tabla (un INSERT … ON DUPLICATE KEY UPDATE también actualiza).</summary>
    private static Dictionary<string, OperacionesDeTabla> UsoEnElCodigo()
    {
        var uso = new Dictionary<string, OperacionesDeTabla>(StringComparer.Ordinal);
        foreach (var archivo in CodigoFuente())
        {
            var texto = File.ReadAllText(archivo);
            foreach (Match m in Sentencia().Matches(texto))
            {
                var verbo = m.Groups[1].Value.TrimStart()[0] is 'I' or 'i' ? OperacionesDeTabla.Insertar : m.Groups[1].Value.TrimStart()[0] is 'U' or 'u' ? OperacionesDeTabla.Actualizar : OperacionesDeTabla.Borrar;
                var tabla = m.Groups[2].Value;
                uso[tabla] = uso.GetValueOrDefault(tabla) | verbo;
                if (verbo == OperacionesDeTabla.Insertar)
                {
                    var resto = texto.Substring(m.Index, Math.Min(900, texto.Length - m.Index));
                    var siguiente = resto.IndexOf("INSERT", 6, StringComparison.OrdinalIgnoreCase);
                    var tramo = siguiente < 0 ? resto : resto[..siguiente];
                    if (tramo.Contains("ON DUPLICATE KEY UPDATE", StringComparison.OrdinalIgnoreCase))
                    {
                        uso[tabla] |= OperacionesDeTabla.Actualizar;
                    }
                }
            }
        }

        return uso;
    }

    /// <summary>Todos los problemas de las declaraciones frente a las migraciones y al código; vacío si cumple.</summary>
    internal static List<string> Evaluar(IReadOnlyList<DeclaracionDeTablas> declaraciones, string raizMigraciones, IReadOnlyDictionary<string, OperacionesDeTabla> uso)
    {
        var problemas = new List<string>();
        var declaradas = declaraciones.SelectMany(d => d.Tablas.Select(t => (Modulo: d.Modulo, Tabla: t))).ToList();

        var enMigraciones = Directory.EnumerateFiles(raizMigraciones, "*.sql", SearchOption.AllDirectories)
            .SelectMany(f => CreaTabla().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value.ToLowerInvariant()))
            .ToHashSet(StringComparer.Ordinal);
        var nombres = declaradas.Select(d => d.Tabla.Nombre).ToList();

        problemas.AddRange(enMigraciones.Except(nombres).OrderBy(t => t, StringComparer.Ordinal).Select(t => $"Falta declarar la tabla '{t}' (la crea una migración)."));
        problemas.AddRange(nombres.Except(enMigraciones).OrderBy(t => t, StringComparer.Ordinal).Select(t => $"Sobra la tabla declarada '{t}': ninguna migración la crea."));
        problemas.AddRange(nombres.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => $"La tabla '{g.Key}' está declarada más de una vez."));
        problemas.AddRange(declaradas.Where(d => !d.Tabla.Nombre.StartsWith(d.Modulo + "_", StringComparison.Ordinal)).Select(d => $"La tabla '{d.Tabla.Nombre}' no es del módulo '{d.Modulo}'."));

        foreach (var (_, tabla) in declaradas)
        {
            var usada = uso.GetValueOrDefault(tabla.Nombre);
            var declarada = tabla.Operaciones & ~OperacionesDeTabla.Leer;
            var sinDeclarar = usada & ~declarada;
            if (sinDeclarar != OperacionesDeTabla.Ninguna)
            {
                problemas.Add($"El código hace {sinDeclarar} en '{tabla.Nombre}' y la declaración no lo concede.");
            }

            var deMas = declarada & ~usada;
            if (!tabla.NoContrastable && deMas != OperacionesDeTabla.Ninguna)
            {
                problemas.Add($"La declaración concede {deMas} en '{tabla.Nombre}' y ningún SQL del código lo usa.");
            }
        }

        return problemas;
    }

    [Fact]
    public void AC_IT055_2_las_declaraciones_de_los_modulos_coinciden_con_las_migraciones_y_con_el_SQL_del_codigo()
    {
        var problemas = Evaluar(CuentasDeBaseDeDatos.Declaraciones, Migraciones, UsoEnElCodigo());

        Assert.True(problemas.Count == 0, string.Join(Environment.NewLine, problemas));
    }

    [Fact]
    public void AC_IT055_2_cada_modulo_del_producto_tiene_su_declaracion()
    {
        var codigos = ModulosDeSucursal.DelProducto.Select(m => m.Declaracion.Codigo).OrderBy(c => c, StringComparer.Ordinal);
        var declarados = CuentasDeBaseDeDatos.Declaraciones.Select(d => d.Modulo).OrderBy(c => c, StringComparer.Ordinal);

        Assert.Equal(codigos, declarados);
    }

    // Literales propios (L4): las tablas que nunca se editan ni se borran, según modelo-fisico.md §6 y BR-INV-001.
    [Theory]
    [InlineData("core_bitacora")]
    [InlineData("inv_movimiento")]
    [InlineData("tal_orden_evento")]
    [InlineData("fis_bitacora")]
    public void AC_IT055_1_las_tablas_de_solo_insercion_no_conceden_actualizar_ni_borrar(string tabla)
    {
        var declarada = CuentasDeBaseDeDatos.Declaraciones.SelectMany(d => d.Tablas).FirstOrDefault(t => t.Nombre == tabla);

        // tal_orden_evento nace con tal/0001 (IT-388): la declaración real la vigila con este literal.
        Assert.True(declarada is null || (declarada.Operaciones & (OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar)) == 0, $"'{tabla}' es de solo inserción.");
    }

    [Fact]
    public void AC_IT055_1_syn_bandeja_salida_no_concede_actualizar_hasta_que_exista_la_cuenta_de_sincronizacion()
    {
        var declarada = CuentasDeBaseDeDatos.Declaraciones.SelectMany(d => d.Tablas).Single(t => t.Nombre == "syn_bandeja_salida");

        Assert.Equal(OperacionesDeTabla.Ninguna, declarada.Operaciones & OperacionesDeTabla.Actualizar);
    }

    [Fact]
    public void BR_IT055_una_tabla_nueva_sin_declarar_hace_fallar_la_regla()
    {
        var carpeta = Path.Combine(_raizTemporal, "inv");
        Directory.CreateDirectory(carpeta);
        File.WriteAllText(Path.Combine(carpeta, "0001_x.sql"), "CREATE TABLE inv_cosa_nueva (id INT) ENGINE=InnoDB;");
        File.WriteAllText(Path.Combine(carpeta, "0002_y.sql"), "CREATE TABLE inv_movimiento (id INT) ENGINE=InnoDB;");
        var declaraciones = new[] { new DeclaracionDeTablas("inv", [new("inv_movimiento", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), new("inv_fantasma", OperacionesDeTabla.Leer)]) };

        var problemas = Evaluar(declaraciones, _raizTemporal, new Dictionary<string, OperacionesDeTabla> { ["inv_movimiento"] = OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar });

        Assert.Contains(problemas, p => p.Contains("Falta declarar la tabla 'inv_cosa_nueva'", StringComparison.Ordinal));
        Assert.Contains(problemas, p => p.Contains("Sobra la tabla declarada 'inv_fantasma'", StringComparison.Ordinal));
        Assert.Contains(problemas, p => p.Contains("Borrar en 'inv_movimiento'", StringComparison.Ordinal));
    }
}
