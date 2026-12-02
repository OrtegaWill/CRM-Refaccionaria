using System.Reflection;

namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>
/// Lo que un módulo declara de sí mismo para las pruebas que cuentan (IT-037): cuántas rutas y permisos tiene, qué migraciones integradas (con su huella) y qué
/// escrituras no aceptan <c>Idempotency-Key</c> a propósito. Cada módulo lo declara en su propio archivo bajo <c>Pruebas/Arquitectura/Cuentas</c>: agregar una
/// ruta, un permiso o una migración cambia solo ese archivo y la carpeta del módulo; ningún total global se edita. Es una decisión, no un descuido.
/// </summary>
/// <param name="Codigo">Código del módulo (<c>ven</c>, <c>inv</c>…).</param>
/// <param name="Rutas">Rutas (método y patrón) que el módulo mapea.</param>
/// <param name="Permisos">Permisos que el módulo declara en su <c>ModuloDeclaracion</c>.</param>
/// <param name="Migraciones">Cada migración integrada como <c>NNNN_nombre:</c> y los primeros 12 caracteres de su huella SHA-256. Editar una integrada cambia la huella y la prueba falla.</param>
/// <param name="EscriturasSinIdempotencia">Rutas de escritura sin <c>.Idempotente()</c> con su motivo, como <c>POST /api/v1/core/sesiones</c>; toda otra escritura debe ser idempotente (regla dura 11).</param>
public abstract record CuentasDelModulo(
    string Codigo,
    int Rutas,
    int Permisos,
    IReadOnlyList<string> Migraciones,
    IReadOnlyList<string>? EscriturasSinIdempotencia = null)
{
    public IReadOnlyList<string> SinIdempotencia => EscriturasSinIdempotencia ?? [];
}

/// <summary>Descubre por reflexión las cuentas que cada módulo declara, sin lista central.</summary>
public static class CuentasDeLosModulos
{
    /// <summary>Los registros concretos de <paramref name="ensamblado"/> bajo <paramref name="espacio"/> que derivan de <see cref="CuentasDelModulo"/>, con constructor sin parámetros.</summary>
    public static IReadOnlyList<CuentasDelModulo> Descubrir(Assembly ensamblado, string espacio)
    {
        ArgumentNullException.ThrowIfNull(ensamblado);
        return
        [
            .. ensamblado.GetTypes()
                .Where(t => !t.IsAbstract && typeof(CuentasDelModulo).IsAssignableFrom(t) && t.Namespace?.StartsWith(espacio, StringComparison.Ordinal) == true)
                .Select(t => (CuentasDelModulo)Activator.CreateInstance(t)!)
                .OrderBy(c => c.Codigo, StringComparer.Ordinal),
        ];
    }

    /// <summary>Las cuentas de los módulos reales, declaradas en <c>Plataforma.Pruebas.Arquitectura.Cuentas</c>.</summary>
    public static IReadOnlyList<CuentasDelModulo> Reales { get; } = Descubrir(typeof(CuentasDeLosModulos).Assembly, "Plataforma.Pruebas.Arquitectura.Cuentas");
}
