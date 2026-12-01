import type { PermisoConcedido } from './sesion.tipos';

/**
 * Una sección del menú se ve si el usuario tiene algún permiso de su módulo: los permisos se
 * nombran `<módulo>.<recurso>.<acción>` (por ejemplo `core.usuario.administrar`), y el prefijo de
 * la sección es `<módulo>.` (IT-014, DEC-098). Sin prefijo no se compara nada: no se ve.
 */
export function seccionVisible(
  permisos: readonly PermisoConcedido[],
  prefijo: string | undefined,
): boolean {
  if (!prefijo) return false;
  return permisos.some((p) => p.permiso.startsWith(prefijo));
}

/** El usuario tiene exactamente ese permiso (por ejemplo `core.usuario.administrar`). El servidor sigue siendo la autoridad. */
export function tienePermiso(permisos: readonly PermisoConcedido[], permiso: string): boolean {
  return permisos.some((p) => p.permiso === permiso);
}
