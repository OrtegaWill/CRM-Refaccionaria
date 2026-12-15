import { MENSAJES_TAL } from '@nucleo/taller';

/** Errores de surtido, devolución, sustitución y cancelación, con la regla a la que responden. */
export const MENSAJES_SURTIDO: Readonly<Record<string, string>> = {
  ...MENSAJES_TAL,
  'BR-TAL-003': 'La línea no está autorizada o no es una refacción que se surta (BR-TAL-003).',
  'BR-TAL-008':
    'La cantidad pasa de lo autorizado pendiente de entregar: una pieza más exige un presupuesto complementario (BR-TAL-008).',
  'BR-TAL-009': 'No se devuelve más de lo que queda de esa entrega (BR-TAL-009).',
  'BR-INV-006': 'No hay existencia suficiente para entregar (BR-INV-006).',
  'BR-CAT-005': 'Ese artículo no está disponible para venderse (BR-CAT-005).',
  'BR-TAL-017':
    'Hay refacciones entregadas sin devolver ni clasificar: la orden no se cancela (BR-TAL-017).',
  'BR-TAL-021': 'No se clasifica más de lo que se consumió (BR-TAL-021).',
  'tal.tecnico.no_asignado': 'Ese técnico no está asignado a la orden.',
  'tal.refaccion.almacen_distinto': 'La pieza está reservada en otro almacén.',
  'tal.refaccion.nada_pendiente': 'No hay nada pendiente por surtir.',
  'tal.refaccion.no_requerida_excede': 'Lo no requerido pasa de lo que se puede dejar de requerir.',
  'tal.entrega_refaccion.ya_registrada': 'Esa entrega ya estaba registrada.',
  'tal.devolucion.entrega_no_valida': 'La entrega original no es de esta línea.',
  'tal.devolucion.consumo_clasificado':
    'Esa pieza ya se clasificó como no cobrada: entra después, como reingreso.',
  'tal.almacen.no_definido': 'Elija a qué almacén de piezas no vendibles regresa.',
  'tal.reingreso.sin_devolucion': 'Primero registra la devolución en ventas.',
  'tal.sustitucion.mismo_concepto': 'Elija una pieza distinta de la original.',
  'tal.sustitucion.excede_pendiente': 'La línea original ya no tiene esa cantidad pendiente.',
  'tal.sustitucion.ya_registrada': 'Esa sustitución ya estaba registrada.',
  'tal.presupuesto.version_abierta':
    'Hay un complementario enviado sin respuesta: cree antes su versión siguiente.',
  'tal.orden.estado_no_admitido': 'La orden no admite esta operación en su estado actual.',
  'tal.orden.anticipo_pendiente':
    'La orden tiene anticipos con saldo: devuélvalos en caja antes de cancelar.',
  'ven.precio.sin_precio': 'Ese artículo no tiene precio para este cliente.',
  'core.version_obsoleta':
    'Otra persona cambió la orden. Se volvió a leer: revise y repita si hace falta.',
};
