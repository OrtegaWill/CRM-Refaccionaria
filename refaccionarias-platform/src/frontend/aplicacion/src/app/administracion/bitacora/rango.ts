/** Días como máximo que abarca una consulta de bitácora (SPEC-CORE-002 §5.1). */
export const DIAS_MAXIMOS_DE_BITACORA = 31;

export const MENSAJE_RANGO_OBLIGATORIO = 'Elige la fecha inicial y la final para consultar.';
export const MENSAJE_RANGO_INVERTIDO = 'La fecha inicial no puede ser posterior a la final.';
export const MENSAJE_RANGO_LARGO = `El rango no puede pasar de ${DIAS_MAXIMOS_DE_BITACORA} días. Acórtalo e inténtalo de nuevo.`;

const UN_DIA_MS = 24 * 60 * 60 * 1000;

/** `AAAA-MM-DD` (valor de `<input type="date">`) como fecha local a las 00:00, o `null` si no es válida. */
function inicioDelDia(texto: string): Date | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(texto);
  if (!m) return null;
  const fecha = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]));
  return Number.isNaN(fecha.getTime()) || fecha.getMonth() !== Number(m[2]) - 1 ? null : fecha;
}

export interface RangoDeBitacora {
  /** ISO 8601 con zona: el inicio del primer día. */
  readonly desde: string;
  /** ISO 8601 con zona: el último instante del último día. */
  readonly hasta: string;
}

/**
 * Valida el rango que pide la bitácora: obligatorio, en orden y de 31 días como máximo contando los dos
 * extremos. Devuelve el rango en ISO 8601 o el texto de lo que hay que corregir.
 */
export function validarRango(
  desde: string,
  hasta: string,
): { readonly rango: RangoDeBitacora } | { readonly error: string } {
  if (!desde || !hasta) return { error: MENSAJE_RANGO_OBLIGATORIO };
  const a = inicioDelDia(desde);
  const b = inicioDelDia(hasta);
  if (!a || !b) return { error: MENSAJE_RANGO_OBLIGATORIO };
  if (a.getTime() > b.getTime()) return { error: MENSAJE_RANGO_INVERTIDO };
  // Los días se cuentan en el calendario (un cambio de horario no suma ni resta un día).
  const dias =
    Math.round(
      (Date.UTC(b.getFullYear(), b.getMonth(), b.getDate()) -
        Date.UTC(a.getFullYear(), a.getMonth(), a.getDate())) /
        UN_DIA_MS,
    ) + 1;
  if (dias > DIAS_MAXIMOS_DE_BITACORA) return { error: MENSAJE_RANGO_LARGO };
  const fin = new Date(b.getFullYear(), b.getMonth(), b.getDate(), 23, 59, 59, 999);
  return { rango: { desde: a.toISOString(), hasta: fin.toISOString() } };
}

/** Fecha local como `AAAA-MM-DD`, para el valor de un `<input type="date">`. */
export function aTextoDeFecha(fecha: Date): string {
  const dos = (n: number) => String(n).padStart(2, '0');
  return `${fecha.getFullYear()}-${dos(fecha.getMonth() + 1)}-${dos(fecha.getDate())}`;
}
