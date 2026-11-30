using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>Dónde está una sucursal en la jerarquía: la empresa y la organización a las que pertenece.</summary>
public sealed record UbicacionDeSucursal(Guid SucursalId, Guid EmpresaId, Guid OrganizacionId, EstadoSucursal Estado);

/// <summary>Persistencia de usuarios. Toda búsqueda va acotada por la organización (BR-CORE-001), salvo la de la sesión.</summary>
public interface IRepositorioUsuarios
{
    Task<bool> ExisteNombreAccesoAsync(Guid organizacionId, string nombreAcceso, CancellationToken cancelacion);

    Task AgregarAsync(Usuario usuario, CancellationToken cancelacion);

    /// <summary>Busca para modificar: la entidad queda seguida y <see cref="GuardarAsync"/> guarda sus cambios.</summary>
    Task<Usuario?> BuscarParaModificarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion);

    /// <summary>
    /// Busca por nombre de acceso para autenticar y bloquea la fila hasta el final de la operación, de modo que dos intentos
    /// simultáneos sobre la misma cuenta se cuenten uno tras otro y no se pierda ningún fallo.
    /// </summary>
    Task<Usuario?> BuscarParaAutenticarAsync(Guid organizacionId, string nombreAcceso, CancellationToken cancelacion);

    Task<Usuario?> BuscarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion);

    /// <summary>Por identificador, sin acotar: lo usa la validación de una sesión, que ya conoce al usuario por su sesión.</summary>
    Task<Usuario?> BuscarPorIdAsync(Guid id, CancellationToken cancelacion);

    Task GuardarAsync(CancellationToken cancelacion);
}

/// <summary>Persistencia de roles. Toda búsqueda va acotada por la empresa o la organización (BR-CORE-001).</summary>
public interface IRepositorioRoles
{
    Task<bool> ExisteNombreAsync(Guid empresaId, string nombre, CancellationToken cancelacion);

    Task AgregarAsync(Rol rol, CancellationToken cancelacion);

    /// <returns>La organización a la que pertenece el rol, o nulo si el rol no existe.</returns>
    Task<Guid?> BuscarOrganizacionDelRolAsync(Guid rolId, CancellationToken cancelacion);
}

/// <summary>Persistencia de asignaciones de rol.</summary>
public interface IRepositorioAsignaciones
{
    Task<bool> ExisteAsync(Guid usuarioId, Guid rolId, TipoDeAlcance tipo, Guid alcanceId, CancellationToken cancelacion);

    Task AgregarAsync(AsignacionRol asignacion, CancellationToken cancelacion);

    /// <summary>Alguna asignación del usuario cubre la sucursal: de la sucursal, de su empresa o de su organización.</summary>
    Task<bool> CubreSucursalAsync(Guid usuarioId, UbicacionDeSucursal sucursal, CancellationToken cancelacion);

    Task<IReadOnlyList<AsignacionRol>> ListarDeUsuarioAsync(Guid usuarioId, CancellationToken cancelacion);
}

/// <summary>Persistencia de sesiones y del historial de accesos.</summary>
public interface IRepositorioSesiones
{
    Task AgregarAsync(Sesion sesion, CancellationToken cancelacion);

    /// <summary>Solo lectura. La sesión cuyo token de acceso tiene ese resumen, en cualquier estado.</summary>
    Task<Sesion?> BuscarPorAccesoAsync(byte[] resumen, CancellationToken cancelacion);

    Task<Sesion?> BuscarParaModificarAsync(Guid id, CancellationToken cancelacion);

    Task<Sesion?> BuscarParaModificarPorRenovacionAsync(byte[] resumen, CancellationToken cancelacion);

    Task<Sesion?> BuscarParaModificarPorRenovacionAnteriorAsync(byte[] resumen, CancellationToken cancelacion);

    Task GuardarAsync(CancellationToken cancelacion);

    /// <summary>Las sesiones activas del usuario, para modificarlas (por ejemplo, cerrarlas al cambiar su contraseña).</summary>
    Task<IReadOnlyList<Sesion>> ListarActivasParaModificarAsync(Guid usuarioId, CancellationToken cancelacion);

    /// <summary>Historial de accesos del usuario, del más reciente al más antiguo (FR-CORE-006).</summary>
    Task<IReadOnlyList<Sesion>> ListarDeUsuarioAsync(Guid usuarioId, int limite, CancellationToken cancelacion);
}
