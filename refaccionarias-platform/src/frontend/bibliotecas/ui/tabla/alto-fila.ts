/**
 * Alto de las filas de la tabla de datos y de su esqueleto (diseno-interfaz.md §4: de 50 a 62 px).
 * La lista virtual necesita el alto como número: ALTO_FILA_BASE refleja el token `--row-height`
 * (56 px) y debe cambiar junto con él; la prueba de la tabla lo comprueba.
 */
export const ALTO_FILA_MIN = 50;
export const ALTO_FILA_MAX = 62;
export const ALTO_FILA_BASE = 56;

/** Ajusta un alto pedido al rango permitido. */
export function altoDeFilaValido(alto: number): number {
  return Math.min(ALTO_FILA_MAX, Math.max(ALTO_FILA_MIN, Math.round(alto)));
}
