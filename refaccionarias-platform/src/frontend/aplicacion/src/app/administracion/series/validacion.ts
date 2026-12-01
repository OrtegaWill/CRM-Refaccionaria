export const MENSAJE_SIGUIENTE_ENTERO =
  'El siguiente folio debe ser un número entero de 1 en adelante.';
export const MENSAJE_LONGITUD = 'La longitud debe ser un número entero de 1 en adelante.';
export const MENSAJE_RETROCESO =
  'El siguiente folio no puede ser menor que el actual: los folios no se reutilizan.';

/** Un entero positivo escrito en un campo, o `null`. */
export function enteroPositivo(texto: string): number | null {
  const t = texto.trim();
  if (!/^\d+$/.test(t)) return null;
  const n = Number(t);
  return Number.isSafeInteger(n) && n >= 1 ? n : null;
}

/**
 * El «siguiente» de una serie nunca va hacia atrás (SPEC-CORE-002 §6.2): al editar no puede ser menor que
 * el vigente. Es solo una ayuda: el 422 `core.serie.retroceso_no_permitido` del servidor es la autoridad.
 */
export function validarSiguiente(
  texto: string,
  vigente: number | null,
): { readonly valor: number } | { readonly error: string } {
  const n = enteroPositivo(texto);
  if (n === null) return { error: MENSAJE_SIGUIENTE_ENTERO };
  if (vigente !== null && n < vigente) return { error: MENSAJE_RETROCESO };
  return { valor: n };
}
