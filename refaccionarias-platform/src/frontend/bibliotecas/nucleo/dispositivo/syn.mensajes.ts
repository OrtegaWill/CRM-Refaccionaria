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
  'syn.dispositivo.tipo_fijo': 'El tipo de una PC ya autorizada no se puede cambiar.',
  'syn.dispositivo.tipo_no_valido': 'El tipo de PC no existe.',
  'syn.dispositivo.transicion_invalida':
    'Esa acción no se puede hacer con la PC en su estado actual.',
  'syn.dispositivo.ya_activada': 'Esa PC ya está activada.',
  'syn.peticion_mal_formada':
    'El cuerpo o los parámetros de la petición no tienen la forma esperada.',
};

// Mensajes de pantalla de la autorización por equipo físico (IT-850; propuesta única, «Mensajes de pantalla»). El de
// código no dice si estaba vencido, usado o equivocado, para no ayudar a quien intente adivinarlo.
export const MENSAJE_EQUIPO_PC_SIN_IDENTIDAD =
  'Esta computadora no está autorizada. Si abriste otra cuenta de Windows, vuelve a la de siempre. Si no, pide un código al administrador y ejecuta «Autorizar equipo».';
export const MENSAJE_EQUIPO_TELEFONO_SIN_IDENTIDAD =
  'Este dispositivo no está autorizado. Pide un código al administrador y escríbelo aquí.';
export const MENSAJE_EQUIPO_IPHONE_OTRO_NAVEGADOR = 'En este iPhone el sistema se abre con Safari.';
export const MENSAJE_EQUIPO_SUSPENDIDO =
  'Este equipo está suspendido. Pide al administrador que lo reactive. No necesitas un código.';
export const MENSAJE_EQUIPO_REVOCADO =
  'Se retiró la autorización de este equipo. Para usarlo otra vez, pide un código nuevo.';
export const MENSAJE_EQUIPO_NO_RECONOCIDO =
  'El certificado de este equipo no está registrado en esta sucursal. Pide ayuda al administrador.';
export const MENSAJE_EQUIPO_CODIGO_NO_VALIDO =
  'El código no es válido o ya venció. Pide uno nuevo.';
export const MENSAJE_EQUIPO_DEMASIADOS_INTENTOS =
  'Hubo demasiados intentos. Espera 15 minutos y vuelve a probar.';

// Pantalla `/autorizar-equipo` de teléfonos y tabletas (IT-855; enmienda de SPEC-SYN-001 §6.5 y contrato de IT-854).
export const MENSAJE_EQUIPO_FALTA_CODIGO =
  'Escribe el código de 8 dígitos que te dio el administrador.';
export const MENSAJE_EQUIPO_EN_PC =
  'En una computadora no se autoriza desde esta página. Pide un código al administrador y ejecuta el programa «Autorizar equipo»; los pasos están en la guía «Autorizar equipos».';
export const MENSAJE_EQUIPO_UNA_SOLA_VEZ =
  'La contraseña se muestra una sola vez y el archivo se descarga una sola vez, durante 5 minutos. Si algo se pierde, pide un código nuevo.';
export const MENSAJE_EQUIPO_INSTALAR =
  'Anota la contraseña, descarga el archivo e instálalo. Después borra el archivo y vuelve a abrir el sistema.';
export const MENSAJE_EQUIPO_ANDROID_OTRO_NAVEGADOR =
  'Abre esta página en Chrome para autorizar este equipo.';
