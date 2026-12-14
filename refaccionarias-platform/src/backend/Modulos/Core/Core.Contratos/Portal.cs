namespace Plataforma.Core.Contratos;

/// <summary>
/// Contexto de una petición del portal central (SPEC-SYN-003 §5). Es propio y no vuelve opcionales los campos de <see cref="SesionActual"/>: una ruta de
/// operación de la sucursal no puede correr con una sesión del portal. Solo existe con el segundo factor ya pasado. <see cref="EmpresaId"/> y
/// <see cref="SucursalesPermitidas"/> los llena el aislamiento (orden 2 de §11); en esta entrega van vacíos.
/// </summary>
public sealed record SesionDePortal(Guid SesionId, Guid UsuarioId, Guid OrganizacionId, Guid? EmpresaId, IReadOnlyList<Guid> SucursalesPermitidas, bool EsOperador);
