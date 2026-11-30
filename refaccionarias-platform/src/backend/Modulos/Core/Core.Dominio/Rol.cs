using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>
/// Conjunto de permisos con nombre de una empresa (FR-CORE-007). En esta iteración solo tiene su estructura: los permisos
/// llegan con el paso 4 y los roles semilla con el paso 6.
/// </summary>
public sealed class Rol : EntidadDeCore
{
    public const int LongitudNombre = 100;

    private Rol()
    {
    }

    public Guid EmpresaId { get; private set; }

    public string Nombre { get; private set; } = string.Empty;

    /// <summary>Un rol semilla se copia para modificarse; el original no se edita (SPEC-CORE-001 §7).</summary>
    public bool EsSemilla { get; private set; }

    public static Resultado<Rol> Crear(Guid id, Guid empresaId, string? nombre, bool esSemilla, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        var errores = new List<DetalleError>();
        var rol = new Rol
        {
            EmpresaId = empresaId,
            Nombre = Validaciones.Texto("nombre", nombre, LongitudNombre, errores),
            EsSemilla = esSemilla,
        };
        if (errores.Count > 0)
        {
            return Resultado.Fallo<Rol>(ErroresCore.DatosInvalidos(errores));
        }

        rol.MarcarCreada(id, ahora, origen);
        return Resultado.Correcto(rol);
    }
}
