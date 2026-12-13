import { MENSAJES_TAL } from '@nucleo/taller';

/** Textos de los errores de OC-09 a OC-13 (`ErroresTaller.cs`). Lo que no está aquí se muestra con el texto del servidor. */
export const MENSAJES_DE_PRESUPUESTO: Readonly<Record<string, string>> = {
  ...MENSAJES_TAL,
  'tal.hallazgo.ya_presupuestado':
    'Ese hallazgo ya está en un presupuesto presentado y no se cambia.',
  'tal.hallazgo.no_abierto': 'Ese hallazgo ya no está abierto.',
  'tal.presupuesto.estado_no_valido': 'El presupuesto no admite esa acción en el estado actual.',
  'tal.presupuesto.borrador_abierto': 'Ya hay un borrador abierto en esta orden.',
  'tal.presupuesto.sin_borrador': 'Ya no hay un borrador abierto: se volvió a leer.',
  'tal.presupuesto.sin_lineas': 'Agregue al menos una línea antes de presentar.',
  'tal.presupuesto.vigencia_no_configurada':
    'Falta configurar los días de vigencia del presupuesto. Pida a un administrador que los capture.',
  'tal.presupuesto.desactualizado':
    'Los precios cambiaron. Revise el total nuevo y vuelva a presentarlo.',
  'tal.presupuesto.version_no_vigente':
    'Esa versión ya no es la vigente. Revise la actual y pida la autorización de nuevo.',
  'tal.presupuesto.vencido': 'El presupuesto venció. Cree una versión nueva.',
  'tal.linea.precio_no_admitido': 'Una refacción no admite precio convenido.',
  'tal.linea.mano_obra_libre_no_configurada':
    'La mano de obra libre no está configurada. Elija un servicio del catálogo.',
  'tal.linea.no_editable': 'Esa línea ya no se puede cambiar.',
  'tal.almacen.no_definido': 'Falta definir el almacén de surtido del taller.',
  'BR-TAL-004': 'Revise los datos de la autorización.',
  'BR-VEN-004': 'El descuento no es válido.',
  'tal.autorizacion.linea_con_trabajo':
    'Esa línea ya tiene trabajo o entrega: su decisión no puede cambiar.',
  'tal.autorizacion.sin_lineas':
    'No puede quedar la orden sin ninguna línea autorizada: cancele la orden.',
  'tal.archivo.no_valido': 'El archivo de evidencia no es válido para esta orden.',
  'ven.precio.sin_precio': 'El concepto no tiene precio de lista.',
  'ven.concepto.inactivo': 'El concepto está inactivo.',
};
