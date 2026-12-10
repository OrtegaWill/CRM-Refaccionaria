/** Textos de los errores de CRM por código (SPEC-CRM-001 §6.1, punto 5, tabla de errores). */
export const MENSAJES_CRM: Readonly<Record<string, string>> = {
  'crm.tarea.transicion_invalida': 'La tarea ya está cerrada.',
  'crm.tarea.fecha_pasada': 'La fecha de compromiso no puede ser anterior a hoy.',
  'crm.tarea.responsable_no_valido':
    'Esa persona no puede atender la tarea: está inactiva, no tiene permiso en esta sucursal o ya es la responsable.',
  'crm.tarea.resultado_requerido': 'Escriba el resultado para cerrar la tarea.',
  'crm.tercero.no_valido': 'El cliente no existe o no es de esta empresa.',
  'crm.tercero.publico_general':
    'No se da seguimiento al público en general: elija un cliente concreto.',
  'crm.contacto.no_valido': 'El contacto no existe, está inactivo o es de otro cliente.',
  'crm.relacionado.no_valido': 'El documento relacionado no es válido.',
  'crm.oportunidad.motivo_requerido': 'Elija el motivo para perder la oportunidad.',
  'crm.oportunidad.transicion_invalida':
    'La oportunidad ya está cerrada y no admite más cambios; se crea otra.',
  'crm.etapa.en_uso': 'La etapa tiene oportunidades abiertas y no se puede desactivar.',
  'crm.prospecto.ya_es_cliente': 'El prospecto ya es cliente: no se convierte otra vez.',
  'crm.segmento.criterio_no_valido':
    'Revise los criterios del segmento: alguno no es válido para este esquema.',
  'crm.segmento.demasiado_grande':
    'El segmento abarca demasiados terceros para consultarlo. Acote los criterios o los días sin compra.',
  'crm.prospecto.posible_duplicado':
    'Ya existe un tercero con ese teléfono. Úselo en lugar de duplicarlo.',
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
};

/** 403 con CRM deshabilitado: lo capturado se puede copiar (punto 10, «Módulo deshabilitado»). */
export const CODIGO_CRM_DESHABILITADO = 'core.modulo.deshabilitado';
export const MENSAJE_CRM_DESHABILITADO = 'El seguimiento no está habilitado.';
