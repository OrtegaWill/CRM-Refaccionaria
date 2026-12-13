/** Textos de los errores del control de calidad (SPEC-TAL-004 §6.1 punto 4). */
export const MENSAJES_CALIDAD: Readonly<Record<string, string>> = {
  'BR-TAL-018':
    'Quien revisa no puede haber trabajado en la orden (BR-TAL-018). La revisión la registra otra persona.',
  'BR-TAL-020':
    'Faltan la lista de calidad vigente o sus puntos obligatorios (BR-TAL-020). Revise los marcados.',
  'tal.calidad.sin_contenido':
    'Sin lista de calidad, agregue al menos una prueba o una observación.',
  'tal.calidad.prueba_incorrecta': 'No puede pasar con una prueba incorrecta.',
  'tal.calidad.retrabajo_requerido': 'Para regresar a trabajo faltan el motivo y un retrabajo.',
  'tal.calidad.ya_aprobada':
    'La orden ya pasó el control de calidad: otra ronda solo puede regresarla a trabajo.',
  'tal.calidad.ya_registrada': 'Esa revisión ya estaba registrada.',
  'tal.orden.transicion_invalida': 'La orden ya no está en control de calidad.',
  'tal.lista.no_vigente':
    'La lista de calidad cambió. Cierre la revisión y vuelva a abrirla para usar la vigente.',
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
};
