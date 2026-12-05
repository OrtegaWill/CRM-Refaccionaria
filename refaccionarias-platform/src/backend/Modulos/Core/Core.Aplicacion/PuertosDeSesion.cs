using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>Dónde está una sucursal en la jerarquía: la empresa y la organización a las que pertenece, y la zona horaria de la empresa.</summary>
public sealed record UbicacionDeSucursal(Guid SucursalId, Guid EmpresaId, Guid OrganizacionId, EstadoSucursal Estado, string ZonaHoraria);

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

    /// <summary>Como <see cref="BuscarParaAutenticarAsync"/>, por identificador: lo usan quienes verifican o cambian la contraseña de la sesión.</summary>
    Task<Usuario?> BuscarParaAutenticarPorIdAsync(Guid organizacionId, Guid id, CancellationToken cancelacion);

    /// <summary>Solo lectura. Existe un usuario con ese nombre de acceso que la empresa ve (con asignación en ella, o sin ninguna y creado en ella).</summary>
    Task<bool> ExisteNombreAccesoEnEmpresaAsync(Guid organizacionId, Guid empresaId, string nombreAcceso, CancellationToken cancelacion);

    Task<Usuario?> BuscarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion);

    /// <summary>Por identificador, sin acotar: lo usa la validación de una sesión, que ya conoce al usuario por su sesión.</summary>
    Task<Usuario?> BuscarPorIdAsync(Guid id, CancellationToken cancelacion);

    /// <summary>
    /// Los usuarios con ese nombre de acceso en cualquier organización, para modificar: solo lo usa el comando del servidor (DEC-101).
    /// </summary>
    Task<IReadOnlyList<Usuario>> BuscarPorNombreAccesoParaModificarAsync(string nombreAcceso, CancellationToken cancelacion);

    Task GuardarAsync(CancellationToken cancelacion);

    Task<PaginaDeDatos<Usuario>> ListarPaginaAsync(Guid organizacionId, EstadoDeUsuario? estado, ParametrosDePagina pagina, CancellationToken cancelacion);

    // Administración de usuarios por empresa (DEC-091, punto 1; IT-015). Un usuario es visible para una empresa si tiene alguna
    // asignación de un rol de esa empresa o, mientras no tiene ninguna asignación, si la empresa en que se creó (empresa de origen,
    // tomada de la sesión del creador) es esa. Un usuario sin asignaciones y sin empresa de origen (anterior a IT-015 y sin dato
    // para rellenarlo) no lo ve nadie.

    /// <summary>Solo lectura. El usuario si es visible para la empresa; nulo si no existe, es de otra organización o no es visible.</summary>
    Task<Usuario?> BuscarDeEmpresaAsync(Guid organizacionId, Guid empresaId, Guid id, CancellationToken cancelacion);

    /// <summary>Como <see cref="BuscarDeEmpresaAsync"/>, pero la entidad queda seguida para modificarla.</summary>
    Task<Usuario?> BuscarDeEmpresaParaModificarAsync(Guid organizacionId, Guid empresaId, Guid id, CancellationToken cancelacion);

    // La búsqueda (IT-021, pendiente 4g) es el texto que debe contener el nombre o el nombre de acceso, sin distinguir mayúsculas; nulo no filtra.
    Task<PaginaDeDatos<Usuario>> ListarDeEmpresaPaginaAsync(
        Guid organizacionId, Guid empresaId, EstadoDeUsuario? estado, string? busqueda, ParametrosDePagina pagina, CancellationToken cancelacion);
}

/// <summary>
/// Persistencia de roles. Un rol de empresa se busca acotado por su empresa (BR-CORE-001); un rol semilla (sin empresa) es de
/// la plataforma y lo ve cualquier empresa para copiarlo.
/// </summary>
public interface IRepositorioRoles
{
    Task<bool> ExisteNombreAsync(Guid empresaId, string nombre, CancellationToken cancelacion);

    Task AgregarAsync(Rol rol, CancellationToken cancelacion);

    /// <returns>La organización a la que pertenece el rol, o nulo si el rol no existe o es semilla (sin empresa).</returns>
    Task<Guid?> BuscarOrganizacionDelRolAsync(Guid rolId, CancellationToken cancelacion);

    /// <summary>Un rol por identificador, sin acotar: lo usa la asignación para conocer la empresa del rol.</summary>
    Task<Rol?> BuscarPorIdAsync(Guid rolId, CancellationToken cancelacion);

    /// <summary>El rol de la empresa o un rol semilla; nulo si es de otra empresa.</summary>
    Task<Rol?> BuscarVisibleAsync(Guid empresaId, Guid rolId, CancellationToken cancelacion);

    /// <summary>Busca para modificar un rol de la empresa: la entidad queda seguida.</summary>
    Task<Rol?> BuscarParaModificarAsync(Guid empresaId, Guid rolId, CancellationToken cancelacion);

    Task<PaginaDeDatos<Rol>> ListarVisiblesPaginaAsync(Guid empresaId, ParametrosDePagina pagina, CancellationToken cancelacion);

    /// <summary>Los permisos que concede el rol, con su código y límite, ordenados por código.</summary>
    Task<IReadOnlyList<ConcesionDeRol>> PermisosDelRolAsync(Guid rolId, CancellationToken cancelacion);

    /// <summary>Sustituye los permisos del rol por <paramref name="concesiones"/>. La entidad del rol debe estar seguida.</summary>
    Task ReemplazarPermisosAsync(Rol rol, IReadOnlyList<RolPermiso> concesiones, CancellationToken cancelacion);

    /// <summary>Guarda los cambios del rol seguido y de sus permisos.</summary>
    Task GuardarAsync(CancellationToken cancelacion);
}

/// <summary>Consulta del catálogo de permisos (datos de referencia de la plataforma).</summary>
public interface IRepositorioPermisos
{
    Task<IReadOnlyList<Permiso>> ListarAsync(CancellationToken cancelacion);

    /// <returns>Los permisos cuyo código está en la lista; los que no existen no aparecen.</returns>
    Task<IReadOnlyList<Permiso>> BuscarPorCodigosAsync(IReadOnlyCollection<string> codigos, CancellationToken cancelacion);
}

/// <summary>Persistencia de asignaciones de rol.</summary>
public interface IRepositorioAsignaciones
{
    Task<bool> ExisteAsync(Guid usuarioId, Guid rolId, TipoDeAlcance tipo, Guid alcanceId, CancellationToken cancelacion);

    Task AgregarAsync(AsignacionRol asignacion, CancellationToken cancelacion);

    /// <summary>Alguna asignación del usuario cubre la sucursal: de la sucursal, de su empresa o de su organización.</summary>
    Task<bool> CubreSucursalAsync(Guid usuarioId, UbicacionDeSucursal sucursal, CancellationToken cancelacion);

    Task<IReadOnlyList<AsignacionRol>> ListarDeUsuarioAsync(Guid usuarioId, CancellationToken cancelacion);

    /// <summary>Las asignaciones del usuario cuyo rol es de la empresa: lo único que un administrador de esa empresa ve (DEC-091).</summary>
    Task<IReadOnlyList<AsignacionRol>> ListarDeUsuarioEnEmpresaAsync(Guid usuarioId, Guid empresaId, CancellationToken cancelacion);

    /// <summary>Busca para modificar una asignación del usuario; nula si no es de ese usuario.</summary>
    Task<AsignacionRol?> BuscarParaModificarAsync(Guid usuarioId, Guid asignacionId, CancellationToken cancelacion);

    /// <summary>Quita la asignación. La entidad debe estar seguida. Es configuración, no una operación confirmada (BR-CORE-005).</summary>
    Task QuitarAsync(AsignacionRol asignacion, CancellationToken cancelacion);

    /// <summary>Las empresas de los roles de todas las asignaciones del usuario, también las de roles sin permisos (DEC-102).</summary>
    Task<IReadOnlyList<Guid>> EmpresasConAsignacionesAsync(Guid usuarioId, CancellationToken cancelacion);

    /// <summary>Todas las asignaciones del usuario con lo que concede cada rol, listas para <see cref="EvaluadorDePermisos"/>.</summary>
    Task<IReadOnlyList<AsignacionEvaluable>> EvaluablesDelUsuarioAsync(Guid usuarioId, CancellationToken cancelacion);

    /// <summary>
    /// Cuántos administradores activos tiene la empresa: usuarios activos con una asignación a un rol de la empresa, con
    /// alcance de toda la empresa, cuyo rol concede <see cref="PermisosDeCore.UsuarioAdministrar"/> y <see cref="PermisosDeCore.RolAdministrar"/>.
    /// </summary>
    Task<int> ContarAdministradoresAsync(Guid empresaId, CancellationToken cancelacion);

    /// <summary>Las empresas de las que el usuario es hoy administrador (misma definición que <see cref="ContarAdministradoresAsync"/>).</summary>
    Task<IReadOnlyList<Guid>> EmpresasQueAdministraAsync(Guid usuarioId, CancellationToken cancelacion);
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

    /// <summary>
    /// Historial de accesos del usuario en las sucursales de la empresa, del más reciente al más antiguo (FR-CORE-006). No incluye
    /// las filas sin sucursal (provisional, DEC-226) ni las de sucursales de otra empresa (BR-CORE-001). Solo lectura.
    /// </summary>
    Task<PaginaDeDatos<Sesion>> ListarDeUsuarioEnEmpresaAsync(Guid empresaId, Guid usuarioId, ParametrosDePagina pagina, CancellationToken cancelacion);
}
