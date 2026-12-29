/**
 * SPEC-VEN-001 §6.1 (DEC-219 H-31 B): un entero de 8 dígitos o más en «Cantidad» es un código leído, no una cantidad.
 * Solo vale para la cantidad: ni precios ni importes tienen este límite.
 */
export const ENTERO_QUE_PARECE_CODIGO = /^\d{8,}$/;
export const MENSAJE_CANTIDAD_QUE_PARECE_CODIGO =
  'La cantidad no puede tener 8 dígitos o más: parece un código leído. Escriba la cantidad; el código se lee en la búsqueda (F2).';

/** Textos de los errores de VEN por código (SPEC-VEN-001 §6.1). Ninguno revela el costo ni datos internos. */
export const MENSAJES_VEN: Readonly<Record<string, string>> = {
  'ven.documento.ya_confirmado': 'Esta venta ya estaba registrada.',
  'ven.calculo.desactualizado':
    'El total cambió desde que usted lo vio. Revise el nuevo total y vuelva a cobrar.',
  'BR-VEN-003': 'Hay productos sin existencia suficiente. Decida qué hacer con cada uno.',
  'BR-VEN-004': 'Una línea no puede tener precio y descuento a mano a la vez.',
  'BR-INV-006':
    'No hay existencia suficiente y la sucursal no permite vender sin existencia. Venda lo disponible o quite la línea.',
  'ven.cliente.no_valido': 'El cliente no existe, está inactivo o no es cliente.',
  'ven.cliente.bloqueado': 'El cliente está bloqueado para ventas.',
  'ven.unidad.requerida': 'Este cliente exige la unidad en cada venta: elija la unidad.',
  'ven.unidad.no_es_del_cliente': 'La unidad no es del cliente de la venta: elija otra.',
  'ven.unidad.inactiva': 'La unidad está dada de baja: elija otra.',
  'ven.concepto.no_valido': 'Uno de los productos no es válido.',
  'ven.concepto.inactivo': 'Uno de los productos está inactivo y no se puede vender.',
  'ven.precio.sin_precio':
    'Un producto no tiene precio vigente, o falta elegir la lista de precios. Pida a quien administra que lo revise en Catálogo, Precios, o en Administración, Parámetros.',
  'ven.documento.sin_lineas': 'Agregue al menos un producto.',
  'ven.almacen.no_definido':
    'Falta elegir el almacén del que sale la venta. Pida a quien administra que lo elija en Administración, Parámetros.',
  'ven.documento.pagos_distintos_del_total': 'Lo pagado no cubre el total de la venta.',
  'ven.documento.cambio_mayor_al_efectivo':
    'El cambio no puede ser mayor que el efectivo recibido. Un pago que no es efectivo no puede pasar de lo que falta.',
  'ven.documento.cancelado': 'El documento está cancelado.',
  'ven.documento.sin_saldo': 'El documento ya no tiene saldo por cobrar.',
  'ven.documento.pago_excede_saldo': 'El pago es mayor que el saldo del documento.',
  'ven.credito.cliente_no_identificado': 'No se puede dar crédito al público en general.',
  'ven.credito.modulo_no_disponible': 'El crédito no está disponible.',
  'fin.credito.sin_linea': 'Este cliente no tiene crédito asignado.',
  'fin.credito.cancelada': 'El crédito de este cliente está cancelado: no puede comprar a crédito.',
  'fin.credito.bloqueado':
    'El cliente tiene documentos vencidos y no puede comprar a crédito hasta ponerse al corriente.',
  'ven.regla.referencia_no_valida': 'El producto o la categoría no existe o está inactivo.',
  'ven.regla.vigencia_en_uso':
    'La regla ya se usó en ventas: la nueva vigencia debe seguir cubriendo esas fechas.',
  'core.autorizacion.no_valida':
    'La autorización ya no sirve: venció, ya se usó o es de otro valor. Vuelva a pedirla.',
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
  'core.version_obsoleta':
    'Otra persona cambió este registro mientras usted lo editaba. Se recargó; revise y vuelva a guardar.',
  'core.ruta.metodo_no_permitido': 'Un documento confirmado no se edita ni se borra.',
  'ven.calculo.precio_convenido_no_valido':
    'El precio convenido solo se admite en conceptos sin existencias.',
  'ven.documento_por_origen.con_datos_distintos':
    'Ya existe el documento de ese origen y clase con otras líneas o importes.',
  'ven.inventario.modulo_no_disponible':
    'La venta movió inventario y el módulo de inventarios no está habilitado. Habilítelo para cancelarla o devolverla.',
};
