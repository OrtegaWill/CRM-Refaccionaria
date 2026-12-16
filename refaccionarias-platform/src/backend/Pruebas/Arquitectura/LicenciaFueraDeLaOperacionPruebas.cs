using System.Reflection;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// CP-SYN-110 (SPEC-SYN-004 §4 principio 1 y §8; IT-685): VEN, POS (Caja), INV, COM, FIN y FIS no dependen de la licencia. La venta no se detiene:
/// ninguno recibe, guarda ni nombra <c>ILicencias</c> ni su implementación. Se vigila el código compilado (firmas) y el fuente (cualquier mención,
/// también un <c>GetService</c>). Literales propios (L4).
/// </summary>
public sealed class LicenciaFueraDeLaOperacionPruebas
{
    private static readonly string[] Operacion = ["Ventas", "Caja", "Inventarios", "Compras", "Finanzas", "Fiscal"];

    private static readonly string[] Prohibidos = ["ILicencias", "TopesDeLicencia", "PuedeAgregarAsync", "ModuloContratadoAsync", "PuedeAsignarRolAsync"];

    private static IEnumerable<Assembly> DeLaOperacion() =>
        CodigoDescubierto.Ensamblados.Where(a => Operacion.Any(m => a.GetName().Name!.StartsWith("Plataforma." + m + ".", StringComparison.Ordinal)));

    private static bool Nombra(Type tipo) =>
        tipo.FullName is "Plataforma.Core.Contratos.ILicencias" or "Plataforma.Core.Aplicacion.Licencias.TopesDeLicencia"
        || (tipo.IsGenericType && tipo.GetGenericArguments().Any(Nombra))
        || (tipo.HasElementType && Nombra(tipo.GetElementType()!));

    private static IEnumerable<string> Usos(Type tipo)
    {
        const BindingFlags Todo = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var c in tipo.GetConstructors(Todo).Where(c => c.GetParameters().Any(p => Nombra(p.ParameterType))))
        {
            yield return $"{tipo.FullName}: constructor {c}";
        }

        foreach (var f in tipo.GetFields(Todo).Where(f => Nombra(f.FieldType)))
        {
            yield return $"{tipo.FullName}.{f.Name}";
        }

        foreach (var p in tipo.GetProperties(Todo).Where(p => Nombra(p.PropertyType)))
        {
            yield return $"{tipo.FullName}.{p.Name}";
        }

        foreach (var m in tipo.GetMethods(Todo).Where(m => Nombra(m.ReturnType) || m.GetParameters().Any(p => Nombra(p.ParameterType))))
        {
            yield return $"{tipo.FullName}.{m.Name}";
        }
    }

    [Fact]
    public void CP_SYN_110_se_vigilan_las_capas_de_los_seis_modulos_de_la_operacion()
    {
        var nombres = DeLaOperacion().Select(a => a.GetName().Name!).ToList();
        foreach (var modulo in Operacion)
        {
            Assert.Contains(nombres, n => n.StartsWith("Plataforma." + modulo + ".Aplicacion", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void CP_SYN_110_ningun_tipo_compilado_de_la_operacion_recibe_ni_guarda_la_licencia()
    {
        var usos = DeLaOperacion()
            .SelectMany(a =>
            {
                try
                {
                    return a.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    return ex.Types.Where(t => t is not null).Select(t => t!);
                }
            })
            .SelectMany(Usos)
            .ToList();

        Assert.True(usos.Count == 0, "La operación depende de la licencia (CP-SYN-110): " + string.Join("; ", usos));
    }

    [Fact]
    public void CP_SYN_110_el_codigo_fuente_de_la_operacion_no_nombra_la_licencia()
    {
        var modulos = Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend", "Modulos");
        var hallazgos = new List<string>();
        foreach (var modulo in Operacion)
        {
            var carpeta = Path.Combine(modulos, modulo);
            Assert.True(Directory.Exists(carpeta), $"No existe {carpeta}");
            foreach (var archivo in Directory.EnumerateFiles(carpeta, "*.cs", SearchOption.AllDirectories)
                .Where(a => !a.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                    && !a.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
            {
                var texto = File.ReadAllText(archivo);
                hallazgos.AddRange(Prohibidos.Where(p => texto.Contains(p, StringComparison.Ordinal)).Select(p => $"{Path.GetRelativePath(modulos, archivo)}: {p}"));
            }
        }

        Assert.True(hallazgos.Count == 0, "La operación nombra la licencia (CP-SYN-110): " + string.Join("; ", hallazgos));
    }
}
