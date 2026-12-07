import type { EstadoDeOrden, EstadoDeRecepcionDeOrden } from './orden.servicio';

export const ETIQUETA_DE_ORDEN: Readonly<Record<EstadoDeOrden, string>> = {
  borrador: 'Borrador',
  autorizada: 'Autorizada',
  enviada: 'Enviada',
  cancelada: 'Cancelada',
  cerrada: 'Cerrada',
};

export const TONO_DE_ORDEN: Readonly<
  Record<EstadoDeOrden, 'informacion' | 'advertencia' | 'correcto' | 'neutra' | 'peligro'>
> = {
  borrador: 'informacion',
  autorizada: 'advertencia',
  enviada: 'correcto',
  cancelada: 'neutra',
  cerrada: 'neutra',
};

export const ETIQUETA_DE_RECEPCION: Readonly<Record<EstadoDeRecepcionDeOrden, string>> = {
  sinRecibir: 'Sin recibir',
  parcial: 'Recibida en parte',
  recibida: 'Recibida',
};

/** Tipos del catálogo `motivos` de CORE; sus valores son del negocio (DN-07) y no se siembran. */
export const TIPO_DE_MOTIVO_CANCELACION_ORDEN = 'cancelacionOrden';
export const TIPO_DE_MOTIVO_CIERRE_ORDEN = 'cierreOrden';
