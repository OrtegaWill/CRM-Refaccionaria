/** Textos de los errores de cancelaciones, devoluciones y reembolsos por código (SPEC-VEN-003 §5.1, SPEC-POS-001 §5.1). */
export const MENSAJES_DEVOLUCION: Readonly<Record<string, string>> = {
  'BR-VEN-013':
    'Se quiere devolver más de lo que queda por devolver. Revise lo que queda en cada línea.',
  'ven.cancelacion.ya_registrada': 'Esta cancelación ya estaba registrada.',
  'ven.devolucion.ya_registrada': 'Esta devolución ya estaba registrada.',
  'ven.cancelacion.con_devoluciones':
    'La venta ya tiene devoluciones: no se cancela; lo que falta se devuelve.',
  'ven.cancelacion.fuera_de_plazo':
    'Ya pasó el plazo para cancelar esta venta. Corresponde una devolución.',
  'ven.cancelacion.motivo_requerido': 'Elija el motivo de la cancelación.',
  'ven.cancelacion.reembolso_distinto':
    'Lo que se devuelve no coincide con lo que se pagó en caja por la venta. Se vuelve a calcular.',
  'ven.documento.cancelacion_bloqueada':
    'Otra área impide cancelar esta venta por ahora (por ejemplo, ya tiene un documento fiscal).',
  'ven.documento.cancelado': 'La venta ya está cancelada.',
  'ven.operacion.requiere_caja':
    'Hay dinero que devolver en caja: la operación se hace con el reembolso.',
  'ven.devolucion.sin_lineas': 'Elija al menos una línea y la cantidad que se devuelve.',
  'ven.devolucion.destino_no_valido':
    'Esa línea no admite ese destino. Una pieza surtida por otro módulo o un servicio solo «no reingresa», y el almacén de regreso debe corresponder al destino: elija en la línea otro almacén o avise al administrador.',
  'ven.devolucion.cliente_no_identificado':
    'Para dejar saldo a favor hace falta un cliente identificado, no el público en general.',
  'ven.devolucion.reembolso_distinto':
    'Lo reembolsado no es lo que el servidor calculó. Se vuelve a calcular; revise y repita.',
  'ven.saldo_favor.modulo_no_disponible':
    'El saldo a favor no está disponible: solo hay reembolso.',
  'ven.saldo_favor.insuficiente': 'El cliente no tiene tanto saldo a favor.',
  'ven.saldo_favor.cliente_no_identificado':
    'El saldo a favor es de un cliente identificado, no del público en general.',
  'ven.aplicacion.ya_registrada': 'Este saldo ya estaba aplicado.',
  'ven.almacen.no_definido':
    'No hay un almacén definido para regresar esta pieza (o el de donde salió ya no está activo). Indique otro almacén en la línea o avise al administrador.',
  'inv.compensacion.excede_original': 'No se puede regresar más existencia de la que salió.',
  'pos.pago.ya_registrado': 'Este reembolso ya estaba registrado.',
  'pos.reembolso.excede_pagado': 'Un reembolso es mayor que lo que se pagó con esa forma de pago.',
  'pos.reembolso.orden_no_valido':
    'Los reembolsos siguen el orden en que se cobró, cada pago hasta lo que pagó. Se vuelve a calcular; revise y repita.',
  'ven.reembolso.excede_pagado':
    'No se puede devolver en caja más de lo que se pagó en caja por esta venta.',
  'ven.devolucion.excede_pagado':
    'No hay de dónde devolver tanto: la venta no recibió ese dinero en caja.',
  'ven.devolucion.motivo_requerido': 'Elija el motivo de la devolución.',
  'ven.devolucion.abonos_a_saldo_favor':
    'Parte de lo devuelto lo pagó el cliente con abonos a una venta a crédito: eso se resuelve como saldo a favor, no como reembolso en dinero. Elija «Saldo a favor».',
  'pos.reembolso.forma_no_permitida':
    'El dinero se devuelve en la misma forma de pago con la que se cobró.',
  'pos.reembolso.excede_efectivo':
    'No hay efectivo suficiente en su caja para este reembolso. Pida a un supervisor que registre una entrada de caja y repita.',
  'pos.turno.de_dia_anterior':
    'Su turno es de un día anterior. Haga el corte en Caja y abra uno nuevo antes de devolver dinero.',
  'BR-POS-001': 'No tiene un turno abierto. Ábralo en Caja para devolver dinero.',
  'BR-POS-002': 'Un reembolso electrónico necesita su referencia.',
  'core.version_obsoleta':
    'Otra persona cambió esta venta mientras usted la revisaba. Se recargó; revise lo que queda por devolver y vuelva a intentar.',
  'core.no_existe': 'La venta no existe o es de otra sucursal.',
};
