import type { ErrorDeApi } from '../comun/llamar-api';

/** Textos de los errores de configuración de FIS por código (SPEC-FIS-001 §6.1 puntos 6, 14 y 15). */
export const MENSAJES_FIS: Readonly<Record<string, string>> = {
  'core.datos_invalidos': 'Revise los datos: alguno no es válido.',
  'fis.emisor.incompleto': 'Primero capture el emisor: RFC, nombre y régimen fiscal.',
  'fis.certificado.no_disponible':
    'No hay certificado de sello disponible o falta la llave maestra de la instalación. Se puede vender, pero no facturar.',
  'fis.proveedor.no_configurado': 'Falta configurar el proveedor de timbrado.',
  'fis.proveedor.no_admitido': 'Ese proveedor de timbrado no está admitido.',
  'fis.proveedor.credencial_incompleta':
    'La llave está incompleta o no corresponde al ambiente: en pruebas empieza con sk_test_ y en producción con sk_live_.',
  'fis.catalogo.no_cargado':
    'Los catálogos del SAT no están cargados. Los carga el instalador de la sucursal.',
  'fis.certificado.no_corresponde': 'La llave no corresponde al certificado.',
  'fis.certificado.contrasena_incorrecta':
    'La llave no abre con esa contraseña, o el archivo de la llave no es válido.',
  'fis.certificado.vencido': 'El certificado no está vigente en este momento.',
  'fis.certificado.de_otro_rfc': 'El RFC del certificado no es el del emisor.',
  'fis.certificado.no_es_de_sello':
    'No se confirmó que sea un certificado de sello digital y no una e.firma. Marque la confirmación si lo es.',
  'fis.certificado.ya_registrado': 'Ese certificado ya está registrado y activo.',
  'fis.certificado.transicion_invalida': 'El certificado ya está retirado.',
  // Facturar y consultar (renglón D).
  'BR-FIS-001':
    'El cliente no tiene datos fiscales válidos. La venta no se bloquea: irá a la factura global (BR-FIS-001).',
  'BR-FIS-002':
    'Esta venta ya está amparada por otro comprobante: se factura una sola vez (BR-FIS-002).',
  'BR-FIS-005': 'Faltan claves del SAT validadas y vigentes. La venta no se detiene (BR-FIS-005).',
  'BR-CAT-006': 'El comprobante no cuadra con la venta y no se timbra (BR-CAT-006).',
  'fis.comprobante.ya_registrado':
    'Ese intento ya se usó con otros datos. Vuelva a abrir la facturación de la venta.',
  'fis.comprobante.sin_timbrar': 'El comprobante aún no está timbrado: todavía no hay XML.',
  'fis.receptor.publico_en_general':
    'El público en general no lleva datos fiscales: elija o dé de alta a quien pide la factura.',
  'fis.receptor.no_es_el_cliente':
    'El receptor no es el cliente de la venta: solo una venta a público en general se factura a otro.',
  'fis.documento.cancelado': 'La venta está cancelada: no se puede facturar.',
  'fis.documento.devuelto_por_completo': 'La venta está devuelta por completo: no se factura.',
  'fis.documento.pendiente_de_cobro':
    'La venta aún no está cobrada por completo: primero se cobra.',
  'fis.documento.credito_no_habilitado': 'Facturar ventas a crédito no está habilitado.',
  'fis.documento.linea_en_cero': 'La venta tiene una línea en cero y no se puede facturar.',
  'fis.documento.moneda_no_admitida': 'La moneda de la venta no se admite para facturar.',
  'fis.forma_pago.requerida': 'Elija la forma de pago.',
  // Factura consolidada (SPEC-VEN-004 §5 y §7).
  'fis.documento.otro_cliente':
    'Ese documento es de otro cliente: la factura consolidada solo junta documentos del mismo cliente.',
  'fis.documento.en_factura_global':
    'Ese documento ya está en una factura global: no entra a la factura consolidada.',
  'fis.forma_pago.distinta':
    'Los documentos marcados no tienen la misma forma de pago: factúrelos por separado.',
  // Factura global (renglón G).
  'fis.global.sin_periodicidad':
    'No está definida la periodicidad de la factura global: no se emite hasta que el contador la confirme.',
  'fis.global.periodo_abierto':
    'El periodo aún no termina: la global se emite con el periodo cerrado.',
  'fis.global.periodo_no_valido':
    'El periodo no corresponde a la periodicidad: con diaria es un solo día; con mensual, un mes completo.',
  'fis.global.sin_documentos': 'Ninguna venta del periodo entra a la global.',
  'fis.global.sin_cobros':
    'El periodo no tuvo ningún cobro: no hay factura global que emitir en cero.',
  'fis.forma_pago.empate_sin_seleccion':
    'Hay empate en la forma de pago: elija una de las empatadas.',
  'fis.forma_pago.seleccion_no_valida':
    'La forma de pago elegida no está entre las empatadas. Vuelva a revisar la propuesta.',
  'fis.global.periodo_ya_emitido':
    'El periodo ya tiene factura global. Las ventas que llegaron después quedan en «ventas sin comprobante».',
  'fis.global.propuesta_desactualizada':
    'Las ventas del periodo cambiaron. Revise la propuesta nueva y vuelva a confirmar.',
  'fis.global.a_credito': 'Venta a crédito.',
  'fis.global.total_en_cero': 'Total en cero.',
  'fis.global.con_comprobante': 'Ya tiene un comprobante.',
  'fis.texto.no_valido':
    'Un texto de la venta o del cliente no se puede poner en la factura. Revíselo.',
  'fis.cancelacion.motivo_no_valido':
    'El motivo de cancelación no es válido. Revise el motivo y, si pide un comprobante que lo sustituya, que esté indicado.',
  'fis.catalogo.archivo_no_valido':
    'El archivo de catálogos no es válido. Revise que sea el archivo correcto y vuelva a cargarlo.',
  'fis.comprobante.con_relacionados':
    'El comprobante tiene notas de crédito vivas relacionadas. Cancélelas antes, en orden.',
  'fis.comprobante.no_descargado':
    'No se pudo descargar el XML de ese folio fiscal. Verifique el folio o intente más tarde.',
  'fis.comprobante.sustitucion_en_curso':
    'El comprobante tiene una sustitución en curso. Espere a que se resuelva: el original no se cancela por separado mientras tanto.',
  'fis.comprobante.transicion_no_valida':
    'Esa acción no es válida con el estado actual del comprobante.',
  'fis.comprobante.ya_enviado':
    'Solo se descarta un comprobante pendiente que no se está enviando ni confirmando: este ya se envió o ya terminó.',
  'fis.nota_credito.en_espera':
    'La nota de crédito todavía no se puede emitir. No se guardó nada; intente de nuevo cuando se cumpla lo que falta.',
  'fis.nota_credito.ya_reintentada':
    'Esa nota de crédito ya se volvió a emitir. Se reintenta el último intento, no uno anterior.',
  'fis.nota_credito.ya_viva': 'La devolución ya tiene otra nota de crédito viva.',
};

interface Detalle {
  readonly campo?: unknown;
  readonly mensaje?: unknown;
}

/**
 * El mensaje del servidor para un campo (`detalle: [{ campo, mensaje }]`), o `null`. Esos textos son los de las reglas del
 * contrato y no llevan certificado, llave ni contraseña (punto 14).
 */
export function errorDeCampo(error: ErrorDeApi | null, campo: string): string | null {
  const detalle = error?.cuerpo?.['detalle'];
  if (!Array.isArray(detalle)) return null;
  const textos = (detalle as Detalle[])
    .filter((d) => d?.campo === campo && typeof d.mensaje === 'string')
    .map((d) => d.mensaje as string);
  return textos.length ? textos.join(' ') : null;
}
