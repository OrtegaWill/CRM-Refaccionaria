/** Textos de los errores de POS por código (SPEC-POS-001 §5.1). No revelan el efectivo esperado ni datos de tarjetas. */
export const MENSAJES_POS: Readonly<Record<string, string>> = {
  'BR-POS-001': 'No hay un turno abierto. Abra su turno en Caja para cobrar.',
  'BR-POS-002':
    'Un pago con tarjeta o transferencia necesita el folio de aprobación de la terminal.',
  'BR-POS-005': 'Esa caja ya tiene un turno abierto.',
  'pos.turno.usuario_con_turno_abierto': 'Ya tiene un turno abierto.',
  'pos.turno.no_abierto': 'No tiene un turno abierto.',
  'pos.turno.de_dia_anterior':
    'Su turno es de un día anterior. Haga el corte y abra uno nuevo antes de cobrar.',
  'pos.turno.transicion_invalida': 'El turno ya no está en un estado que permita esta acción.',
  'pos.turno.motivo_requerido': 'Escriba el motivo de la reapertura.',
  'pos.turno.no_es_el_ultimo': 'Solo se reabre el último turno cerrado de la caja.',
  'pos.caja.inactiva': 'La caja está desactivada.',
  'pos.caja.no_corresponde_a_la_terminal': 'Esta PC está asignada a otra caja.',
  'pos.caja.clave_repetida': 'Ya existe una caja con esa clave en esta sucursal.',
  'pos.caja.dispositivo_ya_asignado': 'Esa PC ya está asignada a otra caja.',
  'pos.caja.dispositivo_invalido': 'Esa PC no es de esta sucursal o está revocada.',
  'pos.caja.con_turno_abierto':
    'La caja tiene un turno abierto: no se puede cambiar ni desactivar.',
  'pos.movimiento.excede_efectivo': 'Esa salida es mayor que el efectivo disponible en la caja.',
  'pos.movimiento.motivo_requerido': 'Elija el motivo del movimiento.',
  'pos.corte.ya_registrado': 'Ese corte ya estaba registrado.',
  'pos.pago.forma_no_valida': 'Una forma de pago no existe o está desactivada.',
  'pos.pago.referencia_no_valida':
    'La referencia parece un número de tarjeta. Escriba solo el folio de aprobación.',
  'pos.pago.ya_registrado': 'Ese cobro ya estaba registrado.',
  'pos.cobro.excede_saldo': 'Lo que cobra es más de lo que falta por pagar.',
  'pos.cobro.documento_tipo_no_valido': 'Ese tipo de documento no se cobra aquí.',
  'ven.documento.sin_saldo': 'Este documento ya no tiene saldo por cobrar.',
  'core.autorizacion.no_valida':
    'La autorización ya no sirve: venció, ya se usó o es de otro valor. Vuelva a pedirla.',
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
  'core.version_obsoleta':
    'Otra persona cambió este registro mientras usted lo editaba. Se recargó; revise y vuelva a intentar.',
  'core.ruta.metodo_no_permitido': 'Un pago, un movimiento o un corte no se edita ni se borra.',
  'pos.arqueo.ya_registrado': 'Ese arqueo ya se registró.',
  'pos.movimiento.ya_registrado': 'Ese movimiento ya se registró.',
};
