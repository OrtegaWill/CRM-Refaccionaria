import type { ErrorDeApi } from '../comun/llamar-api';

/** Textos de los errores de configuración de FIS por código (SPEC-FIS-001 §6.1 puntos 6, 14 y 15). */
export const MENSAJES_FIS: Readonly<Record<string, string>> = {
  'core.datos_invalidos': 'Revisa los datos: alguno no es válido.',
  'fis.emisor.incompleto': 'Primero captura el emisor: RFC, nombre y régimen fiscal.',
  'fis.certificado.no_disponible':
    'No hay certificado de sello disponible o falta la llave maestra de la instalación. Se puede vender, pero no facturar.',
  'fis.proveedor.no_configurado': 'Falta configurar el proveedor de timbrado.',
  'fis.catalogo.no_cargado':
    'Los catálogos del SAT no están cargados. Los carga el instalador de la sucursal.',
  'fis.certificado.no_corresponde': 'La llave no corresponde al certificado.',
  'fis.certificado.contrasena_incorrecta':
    'La llave no abre con esa contraseña, o el archivo de la llave no es válido.',
  'fis.certificado.vencido': 'El certificado no está vigente en este momento.',
  'fis.certificado.de_otro_rfc': 'El RFC del certificado no es el del emisor.',
  'fis.certificado.no_es_de_sello':
    'No se confirmó que sea un certificado de sello digital y no una e.firma. Marca la confirmación si lo es.',
  'fis.certificado.ya_registrado': 'Ese certificado ya está registrado y activo.',
  'fis.certificado.transicion_invalida': 'El certificado ya está retirado.',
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
