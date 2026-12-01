/** Días como máximo que abarca una consulta de bitácora (SPEC-CORE-002 §5.1). */
export const DIAS_MAXIMOS_DE_BITACORA = 31;

export const MENSAJE_RANGO_OBLIGATORIO = 'Elige la fecha inicial y la final para consultar.';
export const MENSAJE_RANGO_INVERTIDO = 'La fecha inicial no puede ser posterior a la final.';
export const MENSAJE_RANGO_LARGO = `El rango no puede pasar de ${DIAS_MAXIMOS_DE_BITACORA} días. Acórtalo e inténtalo de nuevo.`;

const UN_DIA_MS = 24 * 60 * 60 * 1000;

/** `AAAA-MM-DDTHH:mm` (valor de `<input type="datetime-local">`) como fecha local, o `null` si no es válida. */
function fechaConHora(texto: string): Date | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})$/.exec(texto);
  if (!m) return null;
  const fecha = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]), Number(m[4]), Number(m[5]));
  return Number.isNaN(fecha.getTime()) || fecha.getMonth() !== Number(m[2]) - 1 ? null : fecha;
}

export interface RangoDeBitacora {
  /** ISO 8601 con zona: el extremo inicial. */
  readonly desde: string;
  /** ISO 8601 con zona: el extremo final. */
  readonly hasta: string;
}

/**
 * Valida el rango que pide la bitácora (SPEC-CORE-002 §5.1, precisión 8): `desde` y `hasta` son fechas con
 * hora, incluyen los dos extremos y no pasan de 31 días entre sí. Devuelve el rango en ISO 8601 o el texto
 * de lo que hay que corregir.
 */
export function validarRango(
  desde: string,
  hasta: string,
): { readonly rango: RangoDeBitacora } | { readonly error: string } {
  if (!desde || !hasta) return { error: MENSAJE_RANGO_OBLIGATORIO };
  const a = fechaConHora(desde);
  const b = fechaConHora(hasta);
  if (!a || !b) return { error: MENSAJE_RANGO_OBLIGATORIO };
  if (a.getTime() > b.getTime()) return { error: MENSAJE_RANGO_INVERTIDO };
  if (b.getTime() - a.getTime() > DIAS_MAXIMOS_DE_BITACORA * UN_DIA_MS) {
    return { error: MENSAJE_RANGO_LARGO };
  }
  return { rango: { desde: a.toISOString(), hasta: b.toISOString() } };
}

/** Fecha local como `AAAA-MM-DDTHH:mm`, para el valor de un `<input type="datetime-local">`. */
export function aTextoDeFecha(fecha: Date): string {
  const dos = (n: number) => String(n).padStart(2, '0');
  return `${fecha.getFullYear()}-${dos(fecha.getMonth() + 1)}-${dos(fecha.getDate())}T${dos(fecha.getHours())}:${dos(fecha.getMinutes())}`;
}
