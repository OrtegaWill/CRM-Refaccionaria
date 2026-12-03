import type { PermisoConcedido } from './sesion.tipos';

/**
 * Un prefijo que empieza con `*` es un sufijo: `*.autorizar` coincide con todo permiso que termina en
 * `.autorizar` o en `.autorizar_<algo>` (los permisos de autorizar los declara cada módulo; IT-020, SPEC-CORE-002 §5.1).
 */
function coincide(permiso: string, patron: string): boolean {
  if (!patron.startsWith('*')) return permiso.startsWith(patron);
  const sufijo = patron.slice(1);
  // También las variantes `.autorizar_<algo>` (`pos.corte.autorizar_diferencia`, `fin.credito.autorizar_excedente`): sin
  // esto, quien solo puede autorizar un corte no veía la bandeja donde está la solicitud (IT-049, recorrido).
  return permiso.endsWith(sufijo) || permiso.includes(sufijo + '_');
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

/** Módulos que toda PC abre, sin importar su tipo: no aparecen en `modulosDeLaPc`. */
const MODULOS_DE_TODA_PC: readonly string[] = ['core', 'syn'];

/** Todos los módulos: lo que se asume si el servidor no dice cuáles admite la PC. */
export const TODOS_LOS_MODULOS: readonly string[] = ['*'];

/**
 * ¿Esta PC abre el módulo `codigo` (`cat`, `ter`, `ven`…)? Sí si admite todos (`*`), si es CORE o SYN, o si está en
 * la lista (IT-029, C4; BR-SYN-003). Ocultar es comodidad: el servidor responde 403 `syn.dispositivo.modulo_no_admitido`.
 */
export function moduloAdmitido(modulos: readonly string[], codigo: string): boolean {
  const c = codigo.replace(/\.$/, '').toLowerCase();
  return modulos.includes('*') || MODULOS_DE_TODA_PC.includes(c) || modulos.includes(c);
}

/** El usuario tiene exactamente ese permiso (por ejemplo `core.usuario.administrar`). El servidor sigue siendo la autoridad. */
export function tienePermiso(permisos: readonly PermisoConcedido[], permiso: string): boolean {
  return permisos.some((p) => p.permiso === permiso);
}
