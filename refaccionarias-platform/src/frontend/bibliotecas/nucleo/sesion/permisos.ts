import type { PermisoConcedido } from './sesion.tipos';

/**
 * Un prefijo que empieza con `*` es un sufijo: `*.autorizar` coincide con todo permiso que termina en
 * `.autorizar` (los permisos de autorizar los declara cada módulo; IT-020, SPEC-CORE-002 §5.1).
 */
function coincide(permiso: string, patron: string): boolean {
  return patron.startsWith('*') ? permiso.endsWith(patron.slice(1)) : permiso.startsWith(patron);
}

/**
 * Una sección del menú se ve si el usuario tiene algún permiso de su módulo: los permisos se
 * nombran `<módulo>.<recurso>.<acción>` (por ejemplo `core.usuario.administrar`), y el prefijo de
 * la sección es `<módulo>.` (IT-014, DEC-098); una sección puede tener varios prefijos (IT-017). Sin prefijo no se compara nada: no se ve.
 */
export function seccionVisible(
  permisos: readonly PermisoConcedido[],
  prefijo: string | readonly string[] | undefined,
): boolean {
  const prefijos = (typeof prefijo === 'string' ? [prefijo] : (prefijo ?? [])).filter(Boolean);
  if (prefijos.length === 0) return false;
  return permisos.some((p) => prefijos.some((x) => coincide(p.permiso, x)));
}

/** El usuario tiene exactamente ese permiso (por ejemplo `core.usuario.administrar`). El servidor sigue siendo la autoridad. */
export function tienePermiso(permisos: readonly PermisoConcedido[], permiso: string): boolean {
  return permisos.some((p) => p.permiso === permiso);
}
