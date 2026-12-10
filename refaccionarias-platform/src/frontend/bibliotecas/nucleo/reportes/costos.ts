/**
 * Lo que la pantalla nunca muestra sin permiso de costo (SPEC-REP-001 §6.1 punto 3, criterio 2). El servidor ya no lo manda;
 * esta lista es la segunda llave: si un servidor equivocado lo mandara, tampoco aparecería columna, total ni orden.
 * Se listan por clave y no por tipo: `precioLista` es de tipo `costo` y sí se ve.
 */
export const CLAVES_DE_COSTO: ReadonlySet<string> = new Set([
  'costoPromedio',
  'valor',
  'valorPositivo',
  'valorNegativo',
  'valorEnTransito',
  'sinCosto',
  'ventaSinCosto',
  'costoUnitario',
  'costo',
  'margen',
  'margenPorcentaje',
  // Traspasos (IT-475, SPEC-REP-002 §5.2): el costo de envío y lo que se deriva de él.
  'costoEnvio',
  'valorFaltante',
  'valorDanado',
]);

/**
 * Importes de los reportes de compras (SPEC-REP-002 §5.1, IT-466; IT-472): son costo y sin `cat.costo.consultar` no hay columna,
 * total ni orden. Sus claves son genéricas (`importe` es otra cosa en otros reportes), así que se esconden por reporte y no en
 * `CLAVES_DE_COSTO`.
 */
export const REPORTES_DE_COMPRAS: ReadonlySet<string> = new Set([
  'compras-proveedor',
  'pendientes-recibir',
  'ordenes-abiertas',
]);
export const IMPORTES_DE_COMPRAS: ReadonlySet<string> = new Set([
  'importeRecibido',
  'importeDevuelto',
  'importe',
]);

/** Los reportes que solo abre quien tiene `rep.margen.consultar`. */
export const REPORTES_DE_MARGEN: ReadonlySet<string> = new Set(['margenes', 'ventas-bajo-margen']);

export const PERMISO_DE_COSTO = 'cat.costo.consultar';
export const PERMISO_DE_MARGEN = 'rep.margen.consultar';

/** ¿Se puede mostrar esta clave? Sin permiso de costo, las de costo y margen no. */
export const claveVisible = (clave: string, conCosto: boolean): boolean =>
  conCosto || !CLAVES_DE_COSTO.has(clave);

/** Segunda llave, además del servidor: sin permiso de costo, ni columna, ni total, ni orden de importe de compras. */
export const claveVisibleEn = (reporte: string, clave: string, conCosto: boolean): boolean =>
  conCosto ||
  (claveVisible(clave, conCosto) &&
    !(REPORTES_DE_COMPRAS.has(reporte) && IMPORTES_DE_COMPRAS.has(clave)));

/** La clave de un orden (`-ventaNeta` → `ventaNeta`). */
export const claveDeOrden = (orden: string): string =>
  orden.startsWith('-') ? orden.slice(1) : orden;

/** Los reportes de traspasos (IT-478, SPEC-REP-002 §5.2): su periodo no admite fechas futuras. */
export const REPORTES_DE_TRASPASOS: ReadonlySet<string> = new Set([
  'traspasos',
  'en-transito',
  'diferencias-traspaso',
]);
