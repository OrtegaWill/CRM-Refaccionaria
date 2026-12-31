/** Textos de los errores de CAT por código (SPEC-CAT-001 §5.1). */
export const MENSAJES_CAT: Readonly<Record<string, string>> = {
  'cat.concepto.codigo_repetido': 'Ya existe un concepto con ese código.',
  'cat.codigo.repetido': 'Ese código de barras o secundario ya lo usa otro concepto.',
  'cat.alta_urgente.sin_central':
    'Esta sucursal no tiene enlace con la oficina central: aquí no aplica el alta urgente. Use el alta normal del catálogo.',
  'cat.concepto.sin_existencias': 'Solo un producto puede manejar existencias.',
  'cat.concepto.referencia_no_valida':
    'La categoría, la marca, la unidad o el impuesto elegido no existe o está inactivo.',
  'cat.concepto.sustituto_requerido': 'Un concepto sustituido necesita su sustituto.',
  'cat.concepto.sustituto_no_valido':
    'El sustituto no es válido: no puede ser el mismo concepto, ni uno inactivo, ni formar un ciclo.',
  'cat.concepto.cambio_unidad_con_operaciones':
    'La unidad de medida no cambia si el producto ya tiene movimientos. Cree un producto nuevo o una equivalencia.',
  'cat.concepto.transicion_invalida': 'Esta acción no es válida en el estado actual del concepto.',
  'cat.concepto.motivo_requerido': 'Escriba el motivo.',
  'cat.categoria.clave_repetida': 'Ya existe una categoría con esa clave.',
  'cat.categoria.ciclo': 'La categoría padre no puede ser una descendiente de ella misma.',
  'cat.marca.clave_repetida': 'Ya existe una marca con esa clave.',
  'cat.unidad.clave_repetida': 'Ya existe una unidad de medida con esa clave.',
  'cat.unidad.conversion_invalida':
    'Una conversión necesita un factor positivo, otra unidad distinta y no puede repetirse.',
  'cat.clasificacion.en_uso': 'No se puede desactivar: hay conceptos activos que la usan.',
  'cat.lista.clave_repetida': 'Ya existe una lista de precios con esa clave.',
  'cat.lista.moneda_no_valida': 'La moneda de la lista no es válida.',
  'cat.lista.impuesto_no_modificable':
    'La lista ya tiene precios: no se puede cambiar si incluyen impuesto. Cree otra lista.',
  'cat.lista.inactiva': 'La lista de precios está inactiva: no admite precios nuevos.',
  'cat.precio.negativo': 'El precio no puede ser negativo.',
  'cat.precio.vigencia_en_el_pasado': 'La vigencia no puede ser anterior a este momento.',
  'cat.precio.vigencia_traslape':
    'Ya hay un precio programado que se traslapa con esa fecha. Cancélelo antes o elija otra fecha.',
  'cat.precio.concepto_no_valido': 'Ese concepto no existe, está inactivo o no admite precio.',
  'cat.precio.requiere_autorizacion':
    'El precio queda por debajo del costo: capture el precio aparte, con autorización.',
  'cat.precio.sin_cambio': 'El importe es igual al precio vigente: no hay nada que cambiar.',
  'cat.precio.cambio_masivo_vacio': 'El alcance elegido no alcanza ningún concepto.',
  'cat.precio.no_cancelable':
    'Solo se puede cancelar un precio programado que aún no entra en vigor.',
  'cat.importacion.con_errores': 'El archivo tiene errores: no se aplicó nada.',
  'cat.importacion.archivo_no_valido': 'El archivo no es válido. Use la plantilla.',
  'cat.importacion.archivo_demasiado_grande': 'El archivo es demasiado grande.',
  'cat.importacion.fila_repetida': 'La misma clave aparece dos veces en el archivo.',
  'cat.precio.simulacion_requerida':
    'Falta la simulación previa. Simule de nuevo antes de aplicar.',
  'cat.precio.simulacion_obsoleta':
    'Los datos cambiaron desde la simulación. Simule de nuevo antes de aplicar.',
  'cat.importacion.simulacion_requerida':
    'Falta la simulación previa. Simule de nuevo antes de aplicar.',
  'cat.importacion.simulacion_obsoleta':
    'El archivo o los datos cambiaron desde la simulación, o cambió el impuesto por omisión. Simule de nuevo antes de aplicar.',
  'cat.impuesto.clave_repetida': 'Ya existe un impuesto con esa clave.',
  'cat.equivalencia.repetida': 'Esa equivalencia ya existe.',
  'cat.margen.alcance_no_valido':
    'El margen mínimo es de un producto o de una categoría, no de los dos ni de ninguno.',
  'cat.precio_sucursal.sin_politica':
    'No hay política de precio de sucursal para esa lista (o no hay precio de la empresa en esa fecha): sin ella no se admite precio de sucursal.',
  'cat.precio_sucursal.fuera_de_politica':
    'El importe sale del rango que fija la política de la empresa para esta lista.',
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
};
