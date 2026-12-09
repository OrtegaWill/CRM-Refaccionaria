/**
 * Alto de las filas de la tabla de datos y de su esqueleto (diseno-interfaz.md §4; DEC-255: 36 px por omisión,
 * igual al encabezado, de 32 a 62 px). ALTO_FILA_BASE refleja el token `--row-height` (36 px) y debe cambiar
 * junto con él; la prueba de tokens lo comprueba.
 */
export const ALTO_FILA_MIN = 32;
export const ALTO_FILA_MAX = 62;
export const ALTO_FILA_BASE = 36;

/** Ajusta un alto pedido al rango permitido. */
export function altoDeFilaValido(alto: number): number {
  return Math.min(ALTO_FILA_MAX, Math.max(ALTO_FILA_MIN, Math.round(alto)));
}

/**
 * Cuántas filas caben sin desplazar (DEC-255, interruptor «Ver 50 filas» apagado): el alto libre del cuerpo de la
 * tabla entre el alto de la fila, al menos `minimo`. Nunca devuelve más de `maximo` (50, el tamaño de página).
 */
export function filasQueCaben(
  altoLibre: number,
  altoFila: number,
  minimo = 1,
  maximo = 50,
): number {
  const alto = altoDeFilaValido(altoFila);
  const n = Number.isFinite(altoLibre) ? Math.floor(altoLibre / alto) : 0;
  return Math.min(maximo, Math.max(minimo, n));
}
