export const MENSAJES_CIERRE: Readonly<Record<string, string>> = {
  'BR-TAL-011':
    'La orden no se puede cerrar todavía: revise las condiciones pendientes (BR-TAL-011).',
  'BR-TAL-021': 'Lo que se deja de cobrar pasa de lo consumido (BR-TAL-021).',
  'ven.calculo.desactualizado': 'Revisa el nuevo total y vuelve a cerrar.',
  'tal.cierre.ya_registrado': 'Ese cierre ya se había registrado en otra orden.',
  'ven.concepto.inactivo': 'Uno de los productos o conceptos está inactivo y no se puede vender.',
  'ven.cliente.no_valido': 'El cliente no existe, está inactivo o no es cliente.',
  'ven.cliente.bloqueado': 'El cliente está bloqueado para ventas.',
};
