/** Textos de los errores de TAL por código (SPEC-TAL-001 §6.1, punto 4). Los 422 por campo van en su campo. */
export const MENSAJES_TAL: Readonly<Record<string, string>> = {
  'BR-TAL-020': 'Faltan datos obligatorios de la recepción. Revise los campos marcados.',
  'BR-TER-004':
    'La unidad pertenece a otro cliente. Registre primero el cambio de propietario en Clientes.',
  'tal.cliente.no_valido':
    'Ese cliente no puede recibir servicio: no existe, está inactivo o es público en general.',
  'tal.cliente.bloqueado': 'El cliente está bloqueado para ventas.',
  'tal.unidad.no_valida': 'La unidad no existe o está de baja.',
  'tal.unidad.con_orden_abierta': 'La unidad ya tiene una orden abierta.',
  'tal.lista.no_vigente': 'La lista de verificación ya no es la vigente. Vuelva a elegirla.',
  'tal.lista.repetida': 'Ya hay otra lista activa para ese tipo de unidad y momento.',
  'tal.recepcion.lectura_menor': 'La lectura es menor que la última registrada.',
  'tal.recepcion.ya_aceptada': 'La recepción ya fue aceptada y no puede cambiarse.',
  'tal.recepcion.cambio':
    'La recepción cambió mientras el cliente firmaba. Revísela y pida que firme de nuevo.',
  'tal.recepcion.sin_aceptacion': 'Falta la firma del cliente o el motivo de por qué no firma.',
  'tal.archivo.no_valido': 'El archivo no es una imagen o PDF válido para esta orden.',
  'tal.cita.no_valida': 'La cita no es válida para este cliente.',
  'tal.orden.ya_abierta': 'Esa orden ya se había abierto.',
  'tal.orden.transicion_invalida': 'Esta acción no es válida en el estado actual de la orden.',
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
};

export const CODIGO_TAL_DESHABILITADO = 'core.modulo.deshabilitado';
export const MENSAJE_TAL_DESHABILITADO = 'El taller no está habilitado.';
export const AVISO_SIN_CONEXION = 'Sin conexión con el servidor';
