export const MENSAJES_ENTREGA: Readonly<Record<string, string>> = {
  'tal.entrega.ya_registrada': 'La unidad ya se había entregado.',
  'tal.entrega.documento_cancelado':
    'El documento de la orden está cancelado: primero vuelva a cerrar la orden.',
  'tal.entrega.lectura_menor': 'La lectura de salida no puede ser menor que la de ingreso.',
  'tal.entrega.aceptacion_requerida':
    'La entrega lleva la firma del cliente o el motivo por el que no firma.',
  'tal.credito.sin_documento': 'La orden no tiene documento de venta: no hay saldo que pasar.',
  'tal.orden.estado_no_admitido': 'La orden ya no está lista para entregar.',
  'fin.credito.sin_linea': 'El cliente no tiene línea de crédito.',
  'fin.credito.cancelada': 'El crédito del cliente está cancelado.',
  'ven.credito.cliente_no_identificado': 'El crédito pide un cliente identificado.',
  'ven.credito.modulo_no_disponible': 'El crédito no está disponible en esta sucursal.',
  'ven.documento.sin_saldo': 'El documento ya no tiene saldo por pagar.',
};
