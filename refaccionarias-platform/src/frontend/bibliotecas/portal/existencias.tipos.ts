/**
 * Existencia en red del portal (SPEC-SYN-003 §6 y §7.4; contrato fijado en IT-741: `GET /portal/existencias`). Solo lectura.
 * Los nombres se copian de la ficha, no se suponen. El servidor aplica alcance, permiso y la regla de cantidad exacta
 * (DEC-243): sin `inv.existencia.consultar_red_cantidad` el disponible llega nulo y se entrega `hayExistencia`.
 */
export interface SucursalDeExistencia {
  readonly sucursalId: string;
  readonly nombre: string;
  /** Número solo con el permiso de cantidad; si no, nulo. Nunca se infiere de `hayExistencia`. */
  readonly disponible: number | null;
  readonly hayExistencia: boolean | null;
  /** Fecha y hora del dato de esta celda (§7.4). */
  readonly actualizadoEn: string;
}

export interface ConceptoEnRed {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  /** Solo las sucursales que tienen dato; una ausente es «Sin dato», no cero. */
  readonly sucursales: readonly SucursalDeExistencia[];
}

export interface PaginaDeExistencias {
  readonly datos: readonly ConceptoEnRed[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

/** Un filtro vacío no se envía. `q` (2 caracteres o más) o `conceptoId` son obligatorios en el servidor. */
export interface FiltroDeExistencias {
  readonly q?: string;
  readonly empresaId?: string;
  readonly sucursalId?: string;
  readonly pagina: number;
  readonly tamano: number;
}

/** Textos y códigos de la pantalla, copiados a propósito (L4); `portal.mensajes.ts` no se toca en esta ficha. */
export const CODIGO_EXISTENCIAS_SIN_PERMISO = 'core.permiso.denegado';
export const CODIGO_EXISTENCIAS_NO_EXISTE = 'core.no_existe';
export const MENSAJE_EXISTENCIAS_SIN_PERMISO = 'No tienes permiso para consultar existencias';
export const MENSAJE_EXISTENCIAS_NO_EXISTE = 'La empresa o sucursal no existe';
export const MENSAJE_EXISTENCIAS_RED = 'Sin conexión: no se pudo consultar las existencias.';
export const MENSAJE_EXISTENCIAS_FALLO = 'No se pudo consultar las existencias.';
export const MENSAJE_EXISTENCIAS_Q = 'Escriba al menos 2 caracteres para buscar.';
export const MENSAJE_EXISTENCIAS_EMPRESA = 'Elija una empresa.';
export const TEXTO_HAY = 'Hay';
export const TEXTO_NO_HAY = 'No hay';
export const TEXTO_SIN_DATO = 'Sin dato';
export const LARGO_MINIMO_DE_BUSQUEDA = 2;
export const TAMANO_DE_EXISTENCIAS = 50;
