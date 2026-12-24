import { esFecha } from '../inventarios/comun-inv';
import type { AvisoFiscal } from '@nucleo/fiscal';
import { MENSAJES_FIS } from '@nucleo/fiscal';
import type { TonoAviso } from '@ui';

/** Texto del motivo por el que una venta no entra a la global; un código desconocido se muestra tal cual. */
export const motivoEnPalabras = (codigo: string): string => MENSAJES_FIS[codigo] ?? codigo;

export const tonoDeAviso = (a: AvisoFiscal): TonoAviso =>
  a.vencido || a.codigo === 'fis.cola.detenida' ? 'peligro' : 'advertencia';

export const esAvisoDeGlobal = (a: AvisoFiscal): boolean => a.codigo.startsWith('fis.global.');

/** Diseño 2026-12: error de un campo de fecha. Vacío no es error (lo dice el botón al consultar); escrito a medias o mal, sí. */
export function errorDeFecha(texto: string): string | null {
  const t = texto.trim();
  return t && !esFecha(t) ? 'Escribe la fecha como AAAA-MM-DD.' : null;
}
