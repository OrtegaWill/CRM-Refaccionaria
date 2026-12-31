/** Textos de los errores de INV por código (SPEC-INV-001 §5.1 y SPEC-INV-002 §5.1). */
export const MENSAJES_INV: Readonly<Record<string, string>> = {
  'inv.almacen.clave_repetida': 'Ya existe un almacén con esa clave en esta sucursal.',
  'inv.almacen.con_negativos_pendientes':
    'El almacén tiene existencias negativas por regularizar. Regularícelas antes de desactivarlo.',
  'inv.almacen.con_existencia':
    'No se puede desactivar: el almacén tiene existencia, reservas o mercancía en tránsito.',
  'inv.ubicacion.clave_repetida':
    'Ya existe una ubicación con esa clave dentro del mismo nivel superior.',
  'inv.ubicacion.ciclo': 'La ubicación superior no puede ser una descendiente de ella misma.',
  'inv.ubicacion.nivel_no_valido': 'El nivel debe ser el siguiente al de la ubicación superior.',
  'BR-CAT-005': 'Ese concepto no maneja existencias.',
  'BR-INV-003': 'Elija un motivo del catálogo.',
  'BR-INV-004': 'No hay disponible suficiente para reservar esa cantidad.',
  'BR-INV-006':
    'No hay existencia disponible suficiente y la sucursal no permite existencia negativa.',
  'inv.movimiento.costo_requerido': 'Una entrada necesita su costo unitario.',
  'inv.movimiento.origen_con_datos_distintos':
    'Ese documento ya generó un movimiento con otros datos.',
  'inv.movimiento.no_existe': 'El movimiento no existe.',
  'inv.compensacion.excede_original': 'Lo compensado no puede exceder el movimiento original.',
  'inv.apertura.con_errores': 'El archivo tiene errores: no se aplicó nada.',
  'inv.apertura.archivo_no_valido': 'El archivo no es válido. Use la plantilla.',
  'inv.apertura.concepto_con_movimientos':
    'Una existencia inicial solo entra a un producto sin movimientos en ese almacén.',
  'inv.apertura.simulacion_requerida':
    'Falta la simulación previa. Simule de nuevo antes de aplicar.',
  'inv.apertura.simulacion_obsoleta':
    'El archivo o los datos cambiaron desde la simulación. Simule de nuevo antes de aplicar.',
  'inv.reserva.motivo_requerido': 'Escriba el motivo.',
  'inv.reserva.transicion_invalida': 'La reserva ya fue consumida o liberada.',
  'inv.reserva.no_existe': 'La reserva no existe.',
  'inv.reserva.excede_pendiente': 'La cantidad excede lo pendiente de la reserva.',
  'inv.conteo.alcance_vacio': 'El alcance elegido no tiene ningún producto con existencia.',
  'inv.conteo.producto_en_otro_conteo':
    'Un producto ya está en otro conteo abierto de este almacén.',
  'inv.conteo.transicion_invalida': 'Esta acción no es válida en el estado actual del conteo.',
  'inv.conteo.sin_capturas': 'No se puede cerrar un conteo sin ninguna captura.',
  'inv.conteo.recaptura_requerida':
    'El conteo no se cerró: hay productos capturados sin registro de hasta qué movimientos se contaron. Vuelva a capturarlos o cancele el conteo.',
  'inv.conteo.autorizacion_del_contador':
    'Quien contó no puede autorizar las diferencias de su propio conteo.',
  'inv.conteo.motivo_requerido': 'Escriba el motivo.',
  'inv.ajuste.ya_registrado':
    'Ese ajuste ya estaba registrado y no se duplicó. Revíselo en la lista: si lo que usted capturó es distinto, haga una solicitud nueva.',
  'inv.ajuste.sin_lineas': 'Agregue al menos una línea.',
  'inv.ajuste.transicion_invalida': 'Esta acción no es válida en el estado actual del ajuste.',
  'inv.ajuste.autoautorizacion_no_permitida': 'Quien solicitó el ajuste no puede autorizarlo.',
  'inv.traspaso.ya_registrado':
    'Ese traspaso ya estaba registrado y no se duplicó. Revíselo en la lista: si lo que usted capturó es distinto, haga una solicitud nueva.',
  'inv.traspaso.origen_igual_destino': 'El origen y el destino deben ser almacenes distintos.',
  'inv.traspaso.sin_lineas': 'Agregue al menos una línea.',
  'inv.traspaso.concepto_repetido': 'Un producto aparece dos veces en el traspaso.',
  'inv.traspaso.cantidad_mayor_disponible':
    'La cantidad a enviar es mayor que el disponible en el almacén de origen.',
  'inv.traspaso.cantidad_mayor_solicitada': 'No se puede enviar más de lo solicitado.',
  'inv.traspaso.recibido_mayor_enviado': 'Lo recibido más lo dañado no puede exceder lo enviado.',
  'inv.traspaso.motivo_requerido': 'Con diferencia, escriba el motivo del cierre.',
  'inv.traspaso.transicion_invalida': 'Esta acción no es válida en el estado actual del traspaso.',
  'inv.traspaso.sucursal_no_valida':
    'La sucursal elegida no es válida: debe ser otra sucursal activa de su empresa.',
  'inv.traspaso.aun_no_llega':
    'El envío todavía no llega a esta sucursal. Espere a que se sincronice e inténtelo de nuevo.',
  'inv.recepcion.ya_registrada':
    'Esa recepción ya estaba registrada y no se duplicó. Revise lo recibido en el traspaso.',
  'inv.ajuste.recepcion_posterior_sin_conciliar':
    'Después del cierre llegó una recepción que no está conciliada con el ajuste. No se puede autorizar: la salida es rechazar el ajuste y conciliar la diferencia.',
  'inv.producto_almacen.rango_invalido': 'Se exige mínimo, punto de reorden y máximo en ese orden.',
  'inv.verificacion.producto_en_conteo':
    'Un producto está en un conteo sin terminar de ese almacén. Cancele el conteo y después recalcule. No se cambió ningún saldo.',
  'inv.verificacion.origen_inconsistente':
    'Lo reservado o en tránsito calculado resulta negativo: revise las reservas y los traspasos. No se cambió ningún saldo.',
  'core.autorizacion.no_valida': 'La autorización no es válida o venció. Vuelva a intentarlo.',
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
  'inv.ajuste.motivo_requerido': 'Para rechazar un ajuste escriba el motivo.',
  'inv.almacen.no_vendible':
    'Un almacén no vendible no vende, no consume órdenes ni reserva. Use ajuste, merma, traspaso o devolución a proveedor.',
  'inv.compensacion.afecta_reservas':
    'La compensación dejaría la existencia por debajo de lo reservado. Libere o reduzca primero las reservas.',
  'inv.conteo.ajuste_posterior':
    'Otro conteo ya ajustó productos de este después de su apertura. Autorice sin esas líneas, o cancele y vuelva a contar.',
};
