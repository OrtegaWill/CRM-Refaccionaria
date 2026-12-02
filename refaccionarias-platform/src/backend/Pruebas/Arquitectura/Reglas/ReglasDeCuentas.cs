using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>
/// Las reglas de las pruebas que cuentan (IT-037): cada módulo declara sus cuentas y la regla las compara con lo real. Detecta una ruta de un módulo que no
/// declara sus cuentas, una ruta de más o de menos, una ruta sin permiso, una escritura sin idempotencia, un permiso de más o de menos y una migración agregada,
/// retirada o editada. Se corre sobre los módulos reales y sobre módulos que la violan a propósito.
/// </summary>
public static partial class ReglasArquitectura
{
    /// <summary>Los primeros 12 caracteres de la huella con que se declara una migración.</summary>
    public const int LargoDeHuellaDeclarada = 12;

    /// <summary>Migraciones de una carpeta como las declara <see cref="CuentasDelModulo.Migraciones"/>: <c>0001_nombre:huella12</c>.</summary>
    public static IReadOnlyList<string> MigracionesDeCarpeta(string carpeta) =>
        [.. LectorGuiones.Leer(carpeta).Select(g => $"{g.Orden:D4}_{g.Nombre}:{g.Huella[..LargoDeHuellaDeclarada]}")];

    public static ResultadoRegla CuentasDeclaradas(
        IReadOnlyList<IModulo> modulos, IReadOnlyList<CuentasDelModulo> cuentas, IReadOnlyList<RutaDelModulo> rutas, string raizDeMigraciones)
    {
        ArgumentNullException.ThrowIfNull(modulos);
        ArgumentNullException.ThrowIfNull(cuentas);
        ArgumentNullException.ThrowIfNull(rutas);
        var violaciones = new List<string>();
        var codigos = modulos.Select(m => m.Declaracion.Codigo).ToHashSet(StringComparer.Ordinal);

        foreach (var repetido in cuentas.GroupBy(c => c.Codigo).Where(g => g.Count() > 1))
        {
            violaciones.Add($"El módulo '{repetido.Key}' declara sus cuentas más de una vez.");
        }

        foreach (var cuenta in cuentas.Where(c => !codigos.Contains(c.Codigo)))
        {
            violaciones.Add($"Las cuentas de '{cuenta.Codigo}' no corresponden a ningún módulo cargado.");
        }

        foreach (var ruta in rutas.Where(r => !codigos.Contains(r.Modulo)))
        {
            violaciones.Add($"La ruta {ruta} no pertenece a ningún módulo cargado.");
        }

        foreach (var modulo in modulos)
        {
            var codigo = modulo.Declaracion.Codigo;
            var cuenta = cuentas.FirstOrDefault(c => c.Codigo == codigo);
            if (cuenta is null)
            {
                violaciones.Add($"El módulo '{codigo}' no declara sus cuentas (rutas, permisos y migraciones): agregue su archivo bajo Pruebas/Arquitectura/Cuentas.");
                continue;
            }

            var delModulo = rutas.Where(r => r.Modulo == codigo).ToList();
            var distintas = delModulo.Select(r => r.ToString()).Distinct().Count();
            if (distintas != cuenta.Rutas)
            {
                violaciones.Add($"El módulo '{codigo}' declara {cuenta.Rutas} rutas y mapea {distintas}.");
            }

            foreach (var ruta in delModulo.Where(r => r.Acceso is null || !r.Acceso.EsValido))
            {
                violaciones.Add($"La ruta {ruta} del módulo '{codigo}' no declara su acceso (permiso, sesión o sin sesión).");
            }

            foreach (var ruta in delModulo.Where(r => r.EsEscritura && !r.Idempotente && !cuenta.SinIdempotencia.Contains(r.ToString())))
            {
                violaciones.Add($"La escritura {ruta} del módulo '{codigo}' no acepta Idempotency-Key (regla dura 11) y no está declarada como excepción.");
            }

            foreach (var excepcion in cuenta.SinIdempotencia.Where(e => !delModulo.Any(r => r.ToString() == e && r.EsEscritura && !r.Idempotente)))
            {
                violaciones.Add($"La excepción de idempotencia '{excepcion}' del módulo '{codigo}' ya no corresponde a una escritura sin idempotencia.");
            }

            var permisos = modulo.Declaracion.Permisos.Count;
            if (permisos != cuenta.Permisos)
            {
                violaciones.Add($"El módulo '{codigo}' declara {cuenta.Permisos} permisos en sus cuentas y {permisos} en su declaración.");
            }

            var migraciones = MigracionesDeCarpeta(Path.Combine(raizDeMigraciones, codigo));
            if (!migraciones.SequenceEqual(cuenta.Migraciones, StringComparer.Ordinal))
            {
                violaciones.Add($"Las migraciones del módulo '{codigo}' no coinciden con las declaradas (una agregada, retirada o editada): hay [{string.Join(", ", migraciones)}] y se declaran [{string.Join(", ", cuenta.Migraciones)}].");
            }
        }

        return new ResultadoRegla("(f) cada módulo declara sus rutas, permisos y migraciones, y lo declarado coincide con lo real", violaciones);
    }
}
