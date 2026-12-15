namespace Plataforma.Core.Contratos;

/// <summary>
/// Contexto de una petición del portal central (SPEC-SYN-003 §5). Es propio y no vuelve opcionales los campos de <see cref="SesionActual"/>: una ruta de
/// operación de la sucursal no puede correr con una sesión del portal. Solo existe con el segundo factor ya pasado. El alcance (IT-614, §8.5) sale de los
/// roles de la persona, nunca de la petición: <see cref="SucursalesPermitidas"/> son las sucursales de su organización que cubre alguna de sus asignaciones
/// (todas, si <see cref="AdministraOrganizacion"/>); <see cref="EmpresaId"/> es la única empresa que alcanza, o nulo si alcanza varias o ninguna. El operador
/// de la plataforma no alcanza ningún dato del negocio: sus listas van vacías.
/// </summary>
public sealed record SesionDePortal(
    Guid SesionId, Guid UsuarioId, Guid OrganizacionId, Guid? EmpresaId, IReadOnlyList<Guid> SucursalesPermitidas, bool EsOperador, bool AdministraOrganizacion = false);

/// <summary>Qué responde el portal ante un recurso pedido (§6): ajeno o inexistente es lo mismo (404 <c>core.no_existe</c>); visible sin el permiso, 403.</summary>
public enum AccesoDelPortal
{
    NoExiste,
    SinPermiso,
    Permitido,
}

/// <summary>
/// Resultado de cruzar un recurso con el alcance de la sesión: el acceso y, si existe para quien pregunta, la empresa a la que pertenece.
/// <see cref="NombreDeSucursal"/> solo lo llena <see cref="IPermisosDelPortal.EnSucursalAsync"/> y solo con el acceso permitido (IT-652): así otro
/// módulo muestra el nombre sin leer tablas de CORE ni recibir el de una sucursal que el permiso preguntado no deja ver.
/// </summary>
public sealed record AlcanceResuelto(AccesoDelPortal Acceso, Guid EmpresaId, string? NombreDeSucursal = null)
{
    public static AlcanceResuelto NoExiste { get; } = new(AccesoDelPortal.NoExiste, Guid.Empty);
}

/// <summary>
/// Permisos del portal (SPEC-SYN-003 §4, §6 y §8.5; IT-614). Los identificadores de empresa y sucursal son filtros: se cruzan con el alcance de la sesión y
/// nunca lo amplían. Lo evalúa CORE con los roles de la persona y las mismas reglas que la sucursal (un permiso que exige alcance de empresa no lo da una
/// asignación de sucursal). Solo lo registra el anfitrión central.
/// </summary>
public interface IPermisosDelPortal
{
    /// <summary>Permiso sobre toda la organización de la sesión: solo el administrador de la organización (crear empresas, invitar administradores).</summary>
    bool EnOrganizacion(SesionDePortal sesion, string permiso);

    /// <summary>Permiso sobre una empresa de la organización con alcance de toda la empresa (o de la organización).</summary>
    Task<AlcanceResuelto> EnEmpresaAsync(SesionDePortal sesion, Guid empresaId, string permiso, CancellationToken cancelacion);

    /// <summary>Permiso sobre una sucursal de <see cref="SesionDePortal.SucursalesPermitidas"/>.</summary>
    Task<AlcanceResuelto> EnSucursalAsync(SesionDePortal sesion, Guid sucursalId, string permiso, CancellationToken cancelacion);
}

/// <summary>La sesión del portal de la petición en curso (nula fuera del portal o sin segundo factor). La llena el filtro de sesión del portal.</summary>
public interface ISesionDePortalActual
{
    SesionDePortal? Sesion { get; }
}

/// <summary>
/// Marca de una ruta del portal que pide repetir el segundo factor aunque la sesión esté abierta (§8.3: revocar una sucursal, invitar administradores…).
/// La ponen las rutas de otros módulos, que no pueden referenciar el filtro de CORE; el filtro la lee al decidir el nivel de la sesión.
/// </summary>
public sealed class ConfirmacionRecienteDelPortal
{
    private ConfirmacionRecienteDelPortal()
    {
    }

    public static ConfirmacionRecienteDelPortal Instancia { get; } = new();
}
