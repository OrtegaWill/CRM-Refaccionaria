import type { EstadoDeCompra } from '@nucleo/compras';

/** Utilidades de las pantallas de COM (IT-038). Cantidades e importes salen de `comun-inv` y de la utilidad decimal. */

export const ETIQUETA_DE_COMPRA: Readonly<Record<EstadoDeCompra, string>> = {
  registrada: 'Registrada',
  parcial: 'Recibida en parte',
  recibida: 'Recibida',
  cerrada: 'Cerrada',
  cancelada: 'Cancelada',
};

export const TONO_DE_COMPRA: Readonly<
  Record<EstadoDeCompra, 'informacion' | 'advertencia' | 'correcto' | 'neutra'>
> = {
  registrada: 'informacion',
  parcial: 'advertencia',
  recibida: 'correcto',
  cerrada: 'neutra',
  cancelada: 'neutra',
};

/** La compra admite una recepción nueva. */
export const admiteRecepcion = (e: EstadoDeCompra): boolean =>
  e === 'registrada' || e === 'parcial';

/** El `tipo` del catálogo `motivos` de CORE para cada operación. Los valores del catálogo son del negocio y no se siembran. */
export const TIPO_DE_MOTIVO_DEVOLUCION = 'devolucionProveedor';
/** Propuesto: el contrato no nombra el tipo de motivo de una corrección (ver «Contrato por confirmar» de IT-038). */
export const TIPO_DE_MOTIVO_CORRECCION = 'correccionRecepcion';

export const MENSAJE_SIN_MOTIVOS =
  'Todavía no hay motivos configurados para esto. Pide al administrador que los dé de alta en Administración, Catálogos, Motivos.';
