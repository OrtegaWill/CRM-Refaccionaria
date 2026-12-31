/** Textos de los errores de cotizaciones por código (SPEC-VEN-002 §5.1). Ninguno revela el costo ni datos internos. */
export const MENSAJES_COTIZACION: Readonly<Record<string, string>> = {
  'ven.cotizacion.ya_creada':
    'Esa cotización ya existe con otro contenido: lo que usted envió no quedó guardado. Revise desde Cotizaciones lo que quedó guardado.',
  'ven.cotizacion.vigencia_no_configurada':
    'No hay días de vigencia configurados para las cotizaciones. Avise al administrador: no se puede cotizar hasta que los defina.',
  'ven.cotizacion.publico_general_no_permitido':
    'No se cotiza al público en general. Elija un cliente o cree un prospecto con su nombre.',
  'ven.cotizacion.unidad_no_valida': 'La unidad no existe, está inactiva o no es del cliente.',
  'ven.cotizacion.transicion_invalida':
    'La cotización ya no está abierta (se convirtió, venció o se perdió). Se recargó.',
  'ven.cotizacion.con_conversiones':
    'La cotización ya tiene ventas: no se puede corregir. Duplíquela como nueva.',
  'ven.cotizacion.vencida': 'La cotización venció. Duplíquela como nueva con los precios de hoy.',
  'ven.cotizacion.linea_no_existe': 'Una de las líneas no es de esta cotización.',
  'ven.cotizacion.cantidad_excede':
    'La cantidad a convertir es mayor que lo que queda pendiente en la cotización.',
  'ven.cotizacion.cliente_distinto': 'La venta debe ser del mismo cliente de la cotización.',
  'ven.cotizacion.linea_con_precio_propio':
    'Una línea que viene de la cotización conserva su precio y descuento: no se ajustan a mano.',
  'ven.cotizacion.motivo_requerido': 'Elija el motivo por el que se pierde la cotización.',
  'ven.cliente.no_valido': 'El cliente no existe, está inactivo o no es cliente ni prospecto.',
  'core.version_obsoleta':
    'Otra persona cambió esta cotización mientras usted la editaba. Se recargó; revise y vuelva a guardar.',
  'core.no_existe': 'La cotización no existe o es de otra sucursal.',
};
