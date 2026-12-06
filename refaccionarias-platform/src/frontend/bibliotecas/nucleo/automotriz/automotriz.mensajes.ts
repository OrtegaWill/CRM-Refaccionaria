/** Textos de los errores de AUT por código (SPEC-AUT-001 §5.1). Dicen qué pasó y qué hacer (NFR-USA-04). */
export const MENSAJES_AUT: Readonly<Record<string, string>> = {
  'aut.catalogo.de_plataforma':
    'Este dato viene del catálogo de plataforma y no se edita desde la empresa.',
  'aut.configuracion.motor_requerido':
    'Este tipo de parte depende del motor. Elige el motor del vehículo para ver las partes.',
  'aut.tipo_parte.no_valido': 'El tipo de parte no es válido. Elige otro.',
  'aut.busqueda.sin_criterio': 'Escribe un número o un texto, o elige un vehículo.',
  'aut.aplicacion.repetida': 'Esa aplicación ya existe: misma parte, vehículo, posición y lado.',
  'aut.aplicacion.referencia_no_valida': 'La parte o el vehículo ya no existen. Elígelos de nuevo.',
  'aut.aplicacion.posicion_o_lado_no_valido': 'La posición o el lado no son válidos.',
  'aut.aplicacion.transicion_invalida': 'La aplicación ya está revisada o retirada.',
  'aut.numero.vacio': 'El número no puede quedar vacío; escribe letras o dígitos.',
  'aut.numero.repetido': 'Ese número alterno ya está registrado para el producto.',
  'aut.referencia.repetida': 'Esa referencia cruzada ya existe.',
  'aut.referencia.consigo_misma': 'Un número no puede ser equivalente ni sustituto de sí mismo.',
  'aut.referencia.ciclo_de_sustitucion':
    'La sustitución daría un ciclo: un número terminaría sustituyéndose a sí mismo.',
  'aut.vinculo.repetido': 'Ese producto ya está vinculado a esa parte.',
  'aut.vinculo.concepto_no_valido': 'El producto no existe, está inactivo o no es un producto.',
  'aut.vinculo.parte_no_valida': 'La parte de referencia no existe.',
  'aut.version.archivo_no_valido':
    'El archivo no es válido. Revisa que sea el paquete del catálogo.',
  'aut.version.archivo_demasiado_grande': 'El archivo es demasiado grande.',
  'aut.version.numero_no_valido':
    'El número de versión debe ser mayor que el de la última versión activada.',
  'aut.version.numero_con_otro_contenido':
    'Ese número de versión ya existe con otro contenido. Usa un número mayor.',
  'aut.version.con_errores': 'La versión tiene errores: corrígelos y vuelve a cargar el paquete.',
  'aut.version.incompleta':
    'La carga se interrumpió. Vuelve a enviar el mismo archivo para continuar o descarta la versión.',
  'aut.version.en_proceso': 'La versión todavía se está cargando. Espera a que termine.',
  'aut.version.transicion_invalida': 'Esta acción no es válida en el estado actual de la versión.',
  'aut.version.motivo_requerido': 'Escribe el motivo del descarte.',
  'aut.version.pendiente':
    'Ya hay otra versión pendiente. Espera a que termine, o actívala o descártala antes de cargar otra.',
  'aut.unidad.configuracion_no_valida': 'El vehículo elegido ya no existe. Elige otro.',
  'aut.unidad.numero_serie_repetido': 'Ese número de serie ya pertenece a otra unidad.',
  'aut.unidad.unidad_en_baja': 'La unidad está de baja: reactívala antes de cambiar su vehículo.',
  'aut.paquete.fila_repetida': 'La fila repite una llave que ya aparece en el archivo.',
  'aut.paquete.referencia_no_valida': 'La fila apunta a una parte o un vehículo que no existe.',
  'aut.paquete.valor_no_valido': 'La fila trae un valor que no es válido.',
  'aut.paquete.columna_faltante': 'Falta una columna obligatoria.',
  'aut.paquete.concepto_no_existe': 'El código no existe en el catálogo de productos.',
  'aut.unidad.serie_no_estandar':
    'El número de serie no tiene el formato estándar de 17 caracteres. Se guardó así; revísalo por si tiene un error.',
};

/** Texto de una fila con error de un paquete: el del servidor, o el del código si el servidor no lo mandó. */
export function mensajeDeFila(codigo: string, mensaje: string | undefined): string {
  return mensaje || MENSAJES_AUT[codigo] || codigo;
}
