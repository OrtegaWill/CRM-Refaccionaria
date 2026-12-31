/** Textos de los errores de COM por código (SPEC-COM-001 §5.1). Ninguno revela el costo a quien no tiene `cat.costo.consultar`. */
export const MENSAJES_COM: Readonly<Record<string, string>> = {
  'com.proveedor.no_valido':
    'El proveedor no existe, está inactivo o no tiene el rol de proveedor.',
  'com.proveedor.bloqueado': 'El proveedor está bloqueado para compras.',
  'com.compra.documento_repetido': 'Ya hay una compra de ese proveedor con ese documento.',
  'com.compra.sin_lineas': 'Agregue al menos un producto.',
  'com.compra.con_recepciones': 'La compra ya tiene recepciones: no se cancela ni se edita.',
  'com.compra.cancelada': 'La compra está cancelada y no admite recepciones.',
  'com.compra.cerrada': 'La compra está cerrada y no admite recepciones.',
  'com.compra.recibida': 'La compra ya se recibió completa.',
  'com.compra.linea_no_es_de_la_compra': 'Una de las líneas no pertenece a esta compra.',
  'com.concepto.inactivo': 'Uno de los productos está inactivo.',
  'com.almacen.no_definido':
    'No hay un almacén de destino definido. Elija uno o pida al administrador que lo configure.',
  'com.almacen.no_valido': 'Un almacén no es válido: debe estar activo y ser de esta sucursal.',
  'com.inventarios.modulo_no_disponible':
    'Inventarios no está disponible: no se pueden recibir existencias.',
  'com.recepcion.ya_registrada': 'Esa recepción ya estaba registrada.',
  'com.recepcion.sin_lineas': 'Capture al menos una pieza recibida o dañada.',
  'com.recepcion.correccion_sin_existencia':
    'Parte de lo recibido ya se vendió o salió: no hay existencia para corregir esa cantidad.',
  'com.devolucion.ya_registrada': 'Esa devolución ya estaba registrada.',
  'com.devolucion.sin_existencia':
    'No hay existencia suficiente en el almacén para devolver esa cantidad.',
  'com.devolucion.recepcion_no_valida':
    'Una recepción correctiva no se devuelve: devuelva la recepción original.',
  'com.devolucion.sin_lineas': 'Agregue al menos una línea a devolver.',
  'BR-COM-003': 'Lo devuelto no puede exceder lo recibido ni lo que ya se devolvió.',
  'BR-CAT-005': 'Ese producto no maneja existencias: no entra a una compra de mercancía.',
  'inv.movimiento.origen_con_datos_distintos':
    'Esa recepción ya generó un movimiento con otras cantidades.',
  'core.autorizacion.no_valida':
    'La autorización ya no sirve: venció, ya se usó o es de otra línea o de otro valor. Vuelva a pedirla.',
  'com.compra.ya_registrada': 'Esa compra ya estaba registrada con otro contenido.',
  'com.compra.transicion_invalida': 'La compra está en un estado que no admite esa operación.',
  'com.recepcion.no_corregible':
    'Esa recepción no se corrige: una recepción correctiva no se corrige otra vez.',
  'com.producto_proveedor.repetido': 'Ese proveedor ya tiene ese producto.',
  'com.producto_proveedor.codigo_repetido': 'Ese código de proveedor ya lo usa otro producto.',
  'com.operacion.reintentable':
    'El servidor estaba ocupado y no pudo terminar: repita la operación (no se duplica).',
  'core.operacion.reintentable':
    'El servidor estaba ocupado y no pudo terminar: repita la operación (no se duplica).',
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
  'core.version_obsoleta':
    'Otra persona cambió este registro mientras usted trabajaba. Se volvió a leer; revise y confirme de nuevo.',
  'core.ruta.metodo_no_permitido': 'Una recepción o una devolución no se edita ni se borra.',
  'com.recepcion.correccion_afecta_reservas':
    'Parte de lo recibido está reservado. Libere o reduzca primero esas reservas y vuelva a corregir.',
};
