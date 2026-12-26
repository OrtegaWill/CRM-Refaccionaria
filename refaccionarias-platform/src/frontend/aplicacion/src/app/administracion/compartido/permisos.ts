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
/** `x.y.autorizar` y también `x.y.autorizar_<algo>` (`pos.corte.autorizar_diferencia`): todas llevan a la bandeja. */
export const esPermisoDeAutorizar = (permiso: string): boolean =>
  permiso.endsWith(SUFIJO_DE_AUTORIZAR) || permiso.includes(SUFIJO_DE_AUTORIZAR + '_');
export const puedeAutorizar = (permisos: readonly { readonly permiso: string }[]): boolean =>
  permisos.some((p) => esPermisoDeAutorizar(p.permiso));

/** Administración > Exportaciones (IT-892): ver las exportaciones de toda la empresa, sin descargar. Lo declara REP. */
export const PERMISO_EXPORTACIONES = 'rep.exportaciones.administrar';
