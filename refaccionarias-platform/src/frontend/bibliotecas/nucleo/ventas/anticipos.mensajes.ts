/** Textos de los errores de anticipos por código (SPEC-VEN-003 §5.1). Se suman a los de caja y devoluciones. */
export const MENSAJES_ANTICIPO: Readonly<Record<string, string>> = {
  'ven.anticipo.cliente_no_identificado':
    'Un anticipo es de un cliente identificado, no del público en general.',
  'ven.anticipo.saldo_insuficiente': 'El anticipo no tiene tanto saldo.',
  'ven.anticipo.origen_distinto': 'El anticipo es de otro origen y no se aplica a este documento.',
  'ven.aplicacion.ya_registrada': 'Esta aplicación ya estaba registrada.',
  'ven.documento.pago_excede_saldo': 'El importe es mayor que lo que falta por cobrar.',
  'ven.anticipo.ya_registrado': 'Este anticipo ya estaba registrado.',
  'ven.devolucion.ya_registrada': 'Esta devolución ya estaba registrada.',
  'ven.operacion.requiere_caja':
    'Hay dinero que devolver en caja: la operación se hace con el reembolso.',
  'core.version_obsoleta':
    'Otra persona cambió este anticipo mientras usted lo revisaba. Se recargó; revise el saldo y vuelva a intentar.',
  'core.no_existe': 'El anticipo no existe o es de otra sucursal.',
  'BR-POS-001': 'No tiene un turno abierto. Ábralo en Caja.',
  'pos.turno.de_dia_anterior':
    'Su turno es de un día anterior. Haga el corte en Caja y abra uno nuevo.',
};
