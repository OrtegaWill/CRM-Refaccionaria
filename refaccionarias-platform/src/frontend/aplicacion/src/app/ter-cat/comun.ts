/** Utilidades de captura de TER y CAT (IT-024): fechas, importes y enteros escritos por una persona. */

/** `AAAA-MM-DD` o `AAAA-MM-DD HH:mm`, en la hora local, hacia ISO 8601 con zona; `null` si no es una fecha real. */
export function aFechaIso(texto: string): string | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})(?:[ T](\d{2}):(\d{2}))?$/.exec(texto.trim());
  if (!m) return null;
  const [, a, mes, d, h = '0', min = '0'] = m;
  const f = new Date(Number(a), Number(mes) - 1, Number(d), Number(h), Number(min));
  const real =
    f.getFullYear() === Number(a) &&
    f.getMonth() === Number(mes) - 1 &&
    f.getDate() === Number(d) &&
    f.getHours() === Number(h);
  return real ? f.toISOString() : null;
}

/** Un importe con hasta dos decimales (BR-CAT-006), sin signo ni separador de miles; `null` si no lo es. */
export function aImporte(texto: string): number | null {
  const t = texto.trim();
  return /^\d+(\.\d{1,2})?$/.test(t) ? Number(t) : null;
}

/** Un entero no negativo; `null` si no lo es. */
export function aEntero(texto: string): number | null {
  const t = texto.trim();
  return /^\d+$/.test(t) ? Number(t) : null;
}

/** Un número decimal no negativo (porcentajes, factores, lecturas); `null` si no lo es. */
export function aDecimal(texto: string): number | null {
  const t = texto.trim();
  return /^\d+(\.\d+)?$/.test(t) ? Number(t) : null;
}

/** Texto vacío a `undefined`, para no mandar campos en blanco. */
export const sinVacio = (t: string): string | undefined => (t.trim() === '' ? undefined : t.trim());

/** Texto vacío a `null`, para PUT que borran un valor. */
export const o_null = (t: string): string | null => (t.trim() === '' ? null : t.trim());

/** Fecha corta local para mostrar. */
export function mostrarFecha(iso: string | null | undefined): string {
  if (!iso) return '';
  const f = new Date(iso);
  if (Number.isNaN(f.getTime())) return '';
  const dos = (n: number) => String(n).padStart(2, '0');
  return `${f.getFullYear()}-${dos(f.getMonth() + 1)}-${dos(f.getDate())} ${dos(f.getHours())}:${dos(f.getMinutes())}`;
}

/** Un número decimal con signo (un ajuste puede bajar precios); `null` si no lo es. */
export function aDecimalConSigno(texto: string): number | null {
  const t = texto.trim();
  return /^-?\d+(\.\d+)?$/.test(t) ? Number(t) : null;
}

/**
 * Solo lo que cambió: el servidor borra un campo con `null` explícito y no cambia el que no viene (IT-024).
 * Lo que no se editó no se manda (ni como `null`); un campo vaciado sí va como `null`.
 */
export function soloCambios<T extends object>(nuevo: T, actual: object): Partial<T> {
  const previo = actual as Record<string, unknown>;
  const cambios: Record<string, unknown> = {};
  for (const [k, v] of Object.entries(nuevo)) {
    if ((previo[k] ?? null) !== (v ?? null)) cambios[k] = v ?? null;
  }
  return cambios as Partial<T>;
}
