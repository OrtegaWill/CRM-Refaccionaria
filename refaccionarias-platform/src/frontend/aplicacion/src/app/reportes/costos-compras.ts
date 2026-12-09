import { claveVisible } from '@nucleo/reportes';

/**
 * Importes de los reportes de compras (SPEC-REP-002 §5.1, IT-466): son costo y sin `cat.costo.consultar` no hay columna, total ni
 * orden. La lista común (`CLAVES_DE_COSTO`) no los trae: son claves de estos reportes, así que van por reporte y no se
 * esconde `importe` en los demás.
 */
export const REPORTES_DE_COMPRAS: ReadonlySet<string> = new Set([
  'compras-proveedor',
  'pendientes-recibir',
  'ordenes-abiertas',
]);
const IMPORTES_DE_COMPRAS: ReadonlySet<string> = new Set([
  'importeRecibido',
  'importeDevuelto',
  'importe',
]);

/** Segunda llave, además del servidor: sin permiso de costo, ni columna, ni total, ni orden de importe. */
export const claveVisibleEn = (reporte: string, clave: string, conCosto: boolean): boolean =>
  conCosto ||
  (claveVisible(clave, conCosto) &&
    !(REPORTES_DE_COMPRAS.has(reporte) && IMPORTES_DE_COMPRAS.has(clave)));
