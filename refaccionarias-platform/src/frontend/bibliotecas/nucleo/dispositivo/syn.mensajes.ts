/** Textos de los errores de SYN, sincronización y dispositivos (SPEC-SYN-001 §7; P-19). */
export const MENSAJES_SYN: Readonly<Record<string, string>> = {
  'syn.activacion.no_valida':
    'El código no es válido: puede estar mal escrito, vencido, usado o con demasiados intentos.',
  'syn.dato.lo_administra_el_central':
    'Este dato lo administra la oficina central: cámbialo desde allá. Aquí solo se consulta.',
  'syn.datos_invalidos': 'Revisa los datos: alguno no es válido.',
  'syn.desafio.demasiados_intentos':
    'Se pidieron demasiados desafíos sin contestar desde este origen. Espera 15 minutos.',
  'syn.dispositivo.es_el_de_la_sesion':
    'No puedes hacer eso con la PC desde la que operas. Hazlo desde otra PC.',
  'syn.dispositivo.nombre_repetido': 'Ya existe una PC con ese nombre en la sucursal.',
  'syn.dispositivo.tipo_no_valido': 'El tipo de PC no existe.',
  'syn.dispositivo.transicion_invalida':
    'Esa acción no se puede hacer con la PC en su estado actual.',
  'syn.dispositivo.ya_activada': 'Esa PC ya está activada.',
  'syn.peticion_mal_formada':
    'El cuerpo o los parámetros de la petición no tienen la forma esperada.',
};
