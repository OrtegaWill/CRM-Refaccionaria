using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>
/// Conjunto de permisos con nombre (FR-CORE-007). Un rol de empresa pertenece a una empresa y solo vale dentro de ella
/// (DEC-080). Un rol semilla es una plantilla de la plataforma, sin empresa: viene en la migración, no se edita y no se
/// asigna; se copia para crear un rol de empresa (SPEC-CORE-001 §7). Los permisos del rol son filas de <see cref="RolPermiso"/>.
/// </summary>
public sealed class Rol : EntidadDeCore
{
    public const int LongitudNombre = 100;

    private Rol()
    {
    }

    /// <summary>La empresa dueña del rol; nula solo en un rol semilla.</summary>
    public Guid? EmpresaId { get; private set; }

    public string Nombre { get; private set; } = string.Empty;

    public bool EsSemilla { get; private set; }

    /// <summary>
    /// Crea un rol de empresa. Un rol semilla (<paramref name="esSemilla"/>) no tiene empresa y un rol de empresa no es semilla:
    /// la base lo exige con una restricción.
    /// </summary>
    public static Resultado<Rol> Crear(Guid id, Guid? empresaId, string? nombre, bool esSemilla, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (esSemilla != (empresaId is null))
        {
            throw new ArgumentException("Un rol semilla no tiene empresa y un rol de empresa no es semilla.", nameof(esSemilla));
        }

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

    /// <summary>
    /// Cambia el nombre y registra el cambio. Exige la versión que el cliente leyó. Un rol semilla no se edita. Los permisos
    /// los cambia el caso de uso y llama aquí para que la versión del rol suba aunque el nombre sea el mismo.
    /// </summary>
    public Resultado Editar(int versionEsperada, string? nombre, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (EsSemilla)
        {
            return Resultado.Fallo(ErroresCore.RolSemillaNoEditable());
        }

        if (versionEsperada != Version)
        {
            return Resultado.Fallo(ErroresCore.VersionObsoleta("Rol"));
        }

        var errores = new List<DetalleError>();
        var nuevoNombre = Validaciones.Texto("nombre", nombre, LongitudNombre, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo(ErroresCore.DatosInvalidos(errores));
        }

        Nombre = nuevoNombre;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }
}
