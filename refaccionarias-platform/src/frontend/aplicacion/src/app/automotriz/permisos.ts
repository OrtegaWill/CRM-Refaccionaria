import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';

/**
 * Permisos de AUT y de los módulos que lo acompañan (SPEC-AUT-001 §5.1, «Permisos de AUT»). Viven aparte de las
 * pantallas: las rutas y el menú los usan sin cargarlas. Ocultar es comodidad; el servidor sigue siendo la autoridad.
 * Sin permiso de lectura de aplicaciones: un vendedor las ve en la ficha, no en la pantalla de aplicaciones.
 */
export const PERMISOS_AUT = {
  /** Navegación, búsqueda y ficha. */
  consultar: 'cat.producto.consultar',
  /** El precio solo viaja con este permiso (DEC-115). */
  precio: 'cat.precio.consultar',
  /** La existencia solo viaja con este permiso. */
  existencia: 'inv.existencia.consultar',
  revisar: 'aut.compatibilidad.revisar',
  importar: 'aut.catalogo.importar',
  unidad: 'ter.unidad.administrar',
} as const;

type Permisos = readonly PermisoConcedido[];
/** Con ese permiso. */
export const con = (permiso: string) => (p: Permisos) => p.some((x) => x.permiso === permiso);
