// IT-897: el guion `reportes` consulta el día en que vendió, no «hoy», para no fallar al cruzar la medianoche de la sucursal.
// Sin dependencias, para probarlo en Node con un reloj de mentira (ver `dia-de-venta.prueba.mjs`).

/** El día local de la sucursal (México, UTC−6; sin horario de verano desde 2022) para el instante `ms`. */
export const diaLocal = (ms) => new Date(ms - 6 * 3600_000).toISOString().slice(0, 10);

/**
 * Recuerda el día en que el guion vendió (al crearlo) y dice qué día consultar después: ese mismo. `cruzo()` dice si entre la
 * venta y ahora pasó la medianoche, para anotarlo en la salida en lugar de fallar por eso.
 */
export function diaDeVenta(ahora = () => Date.now()) {
  const dia = diaLocal(ahora());
  return {
    dia,
    cruzo: () => diaLocal(ahora()) !== dia,
  };
}
