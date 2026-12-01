/**
 * Permisos de las subsecciones de SPEC-CORE-002 en Administración (IT-020, §5.1). Viven aparte de las
 * pantallas para que el menú los use sin cargarlas.
 */
export const PERMISO_BITACORA = 'core.bitacora.consultar';
/** Parámetros y catálogos generales comparten el permiso de editar parámetros. */
export const PERMISO_PARAMETROS = 'core.parametro.editar';
export const PERMISO_CATALOGOS = 'core.parametro.editar';
export const PERMISO_SERIES = 'core.folio.administrar';
export const PERMISO_MODULOS = 'core.modulo.habilitar';
export const PERMISO_RESPALDO = 'core.respaldo.consultar';

/** Los permisos para autorizar los declara cada módulo junto con su acción (`ven.descuento.autorizar`). */
export const SUFIJO_DE_AUTORIZAR = '.autorizar';
export const puedeAutorizar = (permisos: readonly { readonly permiso: string }[]): boolean =>
  permisos.some((p) => p.permiso.endsWith(SUFIJO_DE_AUTORIZAR));
