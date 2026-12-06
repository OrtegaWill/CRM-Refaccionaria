/** Textos de los errores de TER por código (SPEC-TER-001 §5.1). */
export const MENSAJES_TER: Readonly<Record<string, string>> = {
  'ter.tercero.posible_duplicado': 'Ya hay una ficha parecida. Revisa las coincidencias.',
  'ter.tercero.identificador_fiscal_repetido':
    'Ya existe un tercero con ese identificador fiscal. Usa la ficha existente.',
  'ter.tercero.clasificacion_no_valida': 'La clasificación elegida no existe o está inactiva.',
  'ter.tercero.rol_no_valido': 'Ese rol no es válido para este tercero.',
  'ter.tercero.transicion_invalida':
    'Esa acción no es válida en el estado actual del tercero: un tercero inactivo no se vuelve a inactivar y uno activo no se reactiva.',
  'ter.tercero.rol_no_asignado': 'El tercero no tiene ese rol, así que no se puede quitar.',
  'ter.tercero.rol_repetido': 'El tercero ya tiene ese rol.',
  'ter.tercero.publico_general_no_editable':
    'El identificador fiscal y el tipo de persona del público en general no se editan.',
  'ter.tercero.publico_general_protegido': 'El público en general no se puede inactivar.',
  'ter.tercero.publico_general_no_bloqueable': 'El público en general no se puede bloquear.',
  'ter.tercero.motivo_requerido': 'Escribe el motivo.',
  'ter.contacto.sin_medio': 'El contacto necesita al menos un teléfono o un correo.',
  'ter.direccion.tipo_no_valido': 'El tipo de dirección no es válido.',
  'ter.condicion.rol_no_asignado': 'Ese bloque de condiciones no corresponde a un rol del tercero.',
  'ter.condicion.vigencia_incoherente':
    'La vigencia del descuento no es coherente: la fecha final no puede ser anterior a la inicial y toda vigencia lleva un porcentaje.',
  'ter.condicion.porcentaje_fuera_de_rango': 'El porcentaje debe estar entre 0 y 100.',
  'ter.condicion.tope_fuera_de_rango': 'El tope de descuento debe ser positivo.',
  'ter.condicion.lista_no_existe': 'La lista de precios no existe o está inactiva.',
  'ter.condicion.moneda_no_valida': 'La moneda elegida no existe.',
  'ter.clasificacion.clave_repetida': 'Ya existe una clasificación con esa clave.',
  'ter.tipo_unidad.clave_repetida': 'Ya existe un tipo de unidad con esa clave.',
  'ter.condicion.vendedor_no_valido': 'El vendedor no existe en la empresa.',
  'ter.unidad.identificador_repetido': 'Ya existe una unidad con ese tipo e identificador.',
  'ter.unidad.tipo_no_valido': 'El tipo de unidad no es válido.',
  'ter.unidad.propietario_no_valido':
    'El propietario no existe, está inactivo o no tiene el rol de cliente.',
  'ter.unidad.mismo_propietario': 'Ese cliente ya es el propietario.',
  'ter.unidad.en_baja': 'La unidad está dada de baja.',
  'ter.importacion.archivo_no_valido':
    'El archivo no es válido: revisa que tenga datos, sea CSV y use las columnas de la plantilla.',
  'ter.importacion.archivo_demasiado_grande':
    'El archivo supera el máximo de 50,000 filas o 5 MB. Divídelo en varias cargas.',
  'ter.importacion.simulacion_requerida':
    'Antes de aplicar hay que simular este archivo. Simula de nuevo.',
  'ter.importacion.simulacion_obsoleta':
    'El archivo ya no es el que se simuló. Simula de nuevo antes de aplicar.',
  'ter.importacion.con_errores': 'El archivo tiene errores: no se aplicó nada.',
  'core.datos_invalidos': 'Revisa los datos: alguno no es válido.',
  'ter.importacion.coincidencia_ambigua':
    'La fila coincide con más de una ficha o dirección. Corrige el archivo para que identifique una sola.',
  'ter.importacion.ficha_incompleta':
    'La ficha queda incompleta: falta confirmar el tipo de persona.',
  'ter.importacion.fila_repetida': 'La clave ya viene en otra fila del archivo.',
  'ter.importacion.posible_duplicado':
    'Se parece por nombre o teléfono a otra ficha u otra fila. Se crea como distinta.',
  'ter.importacion.tercero_inactivo': 'Actualiza una ficha inactiva, que sigue inactiva.',
};
