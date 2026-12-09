/** Textos de los errores de REP por código (SPEC-REP-001 §6.1 punto 1 y 4). Ninguno revela costos ni datos de otra persona. */
export const MENSAJES_REP: Readonly<Record<string, string>> = {
  'rep.periodo.requerido': 'Falta una de las fechas del periodo.',
  'rep.periodo.invertido': 'La fecha final es anterior a la inicial.',
  'rep.periodo.excede_maximo':
    'El periodo es demasiado largo para consultarlo en pantalla. Acórtalo.',
  'rep.consulta.demasiado_amplia':
    'La consulta tardó demasiado. Acota el periodo o exporta el reporte.',
  'rep.moneda.mezclada': 'El filtro contiene más de una moneda y no se suman monedas.',
  'rep.alcance.no_permitido': 'No tienes asignación de empresa para consultar varias sucursales.',
  'rep.alcance.demasiadas_filas':
    'Con todas las sucursales el reporte tiene demasiadas filas. Acorta el periodo o el filtro, o consulta una sucursal.',
  'rep.ventas.turnos_abiertos':
    'Hay un turno abierto en el periodo: este desglose se consulta después del corte.',
  'rep.exportacion.demasiadas_filas':
    'El reporte tiene demasiadas filas para un archivo. Acota el periodo o los filtros.',
  'rep.exportacion.demasiadas_en_curso':
    'Ya tienes varias exportaciones en curso. Espera a que terminen.',
  'rep.exportacion.no_lista': 'El archivo todavía se está preparando.',
  'rep.exportacion.caducada': 'El archivo caducó. Vuelve a pedirlo.',
  'rep.antiguedad.sin_rangos': 'Aún no hay rangos de antigüedad configurados.',
  'core.permiso.denegado': 'No tienes permiso para este reporte o para lo que pediste.',
  'core.modulo.deshabilitado': 'El módulo de este reporte no está habilitado.',
  'core.no_existe': 'El reporte, el filtro o la exportación no existe.',
  'core.datos_invalidos': 'Revisa los filtros: alguno no es válido para este reporte.',
  'core.peticion_mal_formada': 'Una fecha o un número del filtro no se entiende. Revísalos.',
  'core.operacion.reintentable':
    'El servidor estaba ocupado y no pudo terminar: vuelve a intentarlo.',
  'rep.exportacion.error_interno':
    'No se pudo generar el archivo por un error del sistema. Pide la exportación de nuevo; si se repite, avisa a soporte.',
  'rep.exportacion.intentos_agotados': 'No se pudo generar el archivo después de varios intentos.',
  'rep.exportacion.permiso_perdido':
    'La persona perdió el permiso o la sucursal del reporte antes de generarlo.',
  'rep.exportacion.usuario_inactivo': 'La persona que pidió la exportación ya no está activa.',
};
