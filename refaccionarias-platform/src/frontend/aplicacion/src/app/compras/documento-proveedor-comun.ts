import type { EstadoDeDocumento, TipoDeDocumento } from './documento-proveedor.servicio';

export const ETIQUETA_DE_TIPO: Readonly<Record<TipoDeDocumento, string>> = {
  factura: 'Factura',
  notaCredito: 'Nota de crédito',
};

export const ETIQUETA_DE_ESTADO: Readonly<Record<EstadoDeDocumento, string>> = {
  vigente: 'Vigente',
  cancelado: 'Cancelado',
};

export const TONO_DE_ESTADO: Readonly<Record<EstadoDeDocumento, 'correcto' | 'neutra'>> = {
  vigente: 'correcto',
  cancelado: 'neutra',
};

/** Tipo del catálogo `motivos` de CORE; sus valores son del negocio (DN-07) y no se siembran. */
export const TIPO_DE_MOTIVO_CANCELACION_DOCUMENTO = 'cancelacionDocumentoProveedor';

/** La tolerancia (DN-11) y los roles (DN-25) no tienen valor del negocio: la pantalla no inventa ninguno. */
export const AVISO_TOLERANCIA =
  'La tolerancia de diferencia es pendiente de dato del negocio (DN-11): sin valor, cualquier diferencia pide autorización.';
