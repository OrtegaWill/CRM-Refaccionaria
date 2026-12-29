import { MENSAJES_POS } from '../pos/pos.mensajes';

/** El renglón del descuento por liquidación (SPEC-FIN-001 §15.6; texto por confirmar, P-DL-2). */
export const ETIQUETA_DESCUENTO_POR_LIQUIDACION = 'Descuento por liquidación';

/** Textos de los errores de FIN por código (SPEC-FIN-001 §5.1) y de los reembolsos de POS que usa la reversa de un abono. */
export const MENSAJES_FIN: Readonly<Record<string, string>> = {
  ...MENSAJES_POS,
  'fin.credito.sin_linea': 'Este cliente no tiene crédito asignado.',
  'fin.credito.cancelada':
    'El crédito de este cliente está cancelado. Puede abonar, pero no comprar a crédito.',
  'fin.credito.cliente_no_valido':
    'Solo un cliente activo puede tener crédito, y no el público en general.',
  'fin.credito.motivo_requerido': 'Para cancelar el crédito escriba el motivo.',
  'fin.abono.ya_registrado': 'Ese abono ya estaba registrado.',
  'fin.abono.cliente_no_valido': 'El cliente no existe o no es cliente de esta empresa.',
  'fin.abono.sin_adeudo':
    'El cliente no tiene documentos abiertos. Para abonar elija que lo que sobre quede como saldo a favor.',
  'fin.abono.excede_adeudo':
    'El abono es mayor que lo que debe el cliente. Elija con él si el sobrante se le da como cambio o queda como saldo a favor.',
  'fin.abono.excede_saldo':
    'Otra caja abonó a ese documento y su saldo bajó. Revise el saldo actual y vuelva a capturar el abono.',
  'fin.abono.documento_no_es_del_cliente': 'Uno de los documentos no es de este cliente.',
  'fin.abono.ya_revertido': 'Ese abono ya estaba revertido.',
  'fin.abono.cambio_excede_efectivo':
    'El cambio solo sale del efectivo recibido. Deje el sobrante como saldo a favor o ajuste el pago.',
  'fin.abono.saldo_favor_usado':
    'El saldo a favor que generó este abono ya se usó. Deshaga primero esa aplicación y vuelva a intentar.',
  'fin.abono.descuento_no_liquida':
    'El descuento solo se otorga al liquidar por completo los documentos y el importe cobrado no los liquida. Otra caja pudo haber abonado: revise el resumen con los importes del servidor y vuelva a cobrar.',
  'fin.abono.descuento_no_convertible':
    'Parte de lo que se pide pasar a saldo a favor fue un descuento por liquidación, no dinero: solo lo abonado en dinero pasa a saldo a favor. Para devolver más, primero revierta el abono.',
  'fin.abono.devuelto_a_saldo_favor':
    'No se puede revertir este abono: una devolución ya pasó a saldo a favor dinero abonado a uno de sus documentos. Mientras sea así, no se revierte ningún abono de ese documento.',
  'fin.saldo_favor.insuficiente': 'El saldo a favor no alcanza.',
  'pos.reembolso.excede_pagado': 'Se intenta devolver más de lo que se pagó en ese pago.',
  'pos.reembolso.forma_no_permitida':
    'El dinero se devuelve en la misma forma de pago en que se recibió.',
  'pos.reembolso.excede_efectivo':
    'No hay efectivo suficiente en su caja para devolverlo. Pida al supervisor que registre una entrada de caja y vuelva a intentar.',
  'core.autorizacion.no_valida':
    'La autorización ya no sirve: venció, ya se usó o es de otro valor. Vuelva a pedirla.',
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
  'core.version_obsoleta':
    'Otra persona cambió este registro mientras usted trabajaba. Se volvió a leer; revise y confirme de nuevo.',
  'core.ruta.metodo_no_permitido':
    'Un documento por cobrar, un abono o un saldo no se edita ni se borra.',
  'fin.documento_cobrar.no_existe': 'La venta no tiene un documento por cobrar.',
  'fin.documento_cobrar.ya_registrado':
    'Ese documento de venta ya tiene un documento por cobrar con otro cliente o importe.',
  'fin.saldo_favor.cliente_no_valido':
    'El saldo a favor es de un cliente identificado de la empresa, no del público en general.',
  'fin.saldo_favor.destino_con_datos_distintos':
    'Ese destino ya consumió saldo a favor por otro importe o de otro cliente.',
  'fin.saldo_favor.ya_registrado':
    'Ese origen ya generó un saldo a favor con otro cliente o importe.',
  'fin.saldo_favor_proveedor.insuficiente':
    'El saldo a favor del proveedor ya no alcanza para ese importe. Se volvió a leer: revise el saldo y corrija el importe.',
  'fin.saldo_favor_proveedor.no_coincide':
    'El saldo a favor y el documento deben ser del mismo proveedor y de esta sucursal.',
  'fin.saldo_favor_proveedor.ya_registrado':
    'Esa aplicación del saldo a favor ya estaba registrada.',
  'fin.saldo_favor_proveedor.ya_revertido': 'Esa aplicación del saldo a favor ya estaba revertida.',
  'fin.por_pagar.excede_saldo':
    'El documento ya debe menos que el importe que quiere aplicar. Se volvió a leer: revise su saldo y corrija el importe.',
  'fin.saldo_inicial.cliente_no_encontrado': 'No hay un cliente de la empresa con esa clave.',
  'fin.saldo_inicial.fecha_posterior_al_corte':
    'La fecha del documento es posterior a la fecha de corte.',
  'fin.saldo_inicial.referencia_repetida':
    'La misma referencia de este cliente y tipo ya está antes en el archivo.',
  'fin.saldo_inicial.vence_anterior': 'El vencimiento es anterior a la fecha del documento.',
  'fin.saldo_inicial.ya_cargado':
    'Esa partida ya está cargada. Para corregirla, reviértala primero.',
};
