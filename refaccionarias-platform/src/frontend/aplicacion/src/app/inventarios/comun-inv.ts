/** Utilidades de las pantallas de INV (IT-030): cantidades, costos, personas y fechas. */

const CANTIDAD = new Intl.NumberFormat('es-MX', { maximumFractionDigits: 4 });
const COSTO = new Intl.NumberFormat('es-MX', {
  style: 'currency',
  currency: 'MXN',
  minimumFractionDigits: 4,
  maximumFractionDigits: 4,
});
const IMPORTE = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });

/** Una cantidad, con hasta cuatro decimales; vacía si no hay. */
export const cantidad = (n: number | null | undefined): string =>
  n === null || n === undefined ? '' : CANTIDAD.format(n);

/** Un costo unitario con cuatro decimales (SC-013). */
export const costoUnitario = (n: number | null | undefined): string =>
  n === null || n === undefined ? '' : COSTO.format(n);

/** Un importe con dos decimales. */
export const importe = (n: number | null | undefined, moneda = 'MXN'): string =>
  n === null || n === undefined
    ? ''
    : moneda === 'MXN'
      ? IMPORTE.format(n)
      : `${new Intl.NumberFormat('es-MX', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(n)} ${moneda}`;

/** El nombre de una persona que el servidor manda como texto o como `{ id, nombre }`. */
export function persona(u: string | { readonly nombre: string } | null | undefined): string {
  if (u === null || u === undefined) return '';
  return typeof u === 'string' ? u : u.nombre;
}

/** `codigo · nombre` si el servidor los manda; si no, un texto que no inventa nada. */
export function concepto(c: { codigo?: string; nombre?: string }): string {
  return [c.codigo, c.nombre].filter(Boolean).join(' · ') || 'Concepto sin nombre';
}

/** Un número no negativo con hasta cuatro decimales, como se captura una cantidad; `null` si no lo es. */
export function aCantidad(texto: string): number | null {
  const t = texto.trim().replace(/,/g, '');
  return /^\d+(\.\d{1,4})?$/.test(t) ? Number(t) : null;
}

/** Un costo unitario con hasta cuatro decimales; `null` si no lo es. */
export function aCosto(texto: string): number | null {
  const t = texto.trim();
  return /^\d+(\.\d{1,4})?$/.test(t) ? Number(t) : null;
}

/** Hoy, `AAAA-MM-DD`, en la hora local. */
export function hoy(): string {
  const f = new Date();
  const dos = (n: number) => String(n).padStart(2, '0');
  return `${f.getFullYear()}-${dos(f.getMonth() + 1)}-${dos(f.getDate())}`;
}

/** ¿Es una fecha `AAAA-MM-DD` real? */
export function esFecha(t: string): boolean {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(t.trim());
  if (!m) return false;
  const f = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]));
  return (
    f.getFullYear() === Number(m[1]) &&
    f.getMonth() === Number(m[2]) - 1 &&
    f.getDate() === Number(m[3])
  );
}

export const ETIQUETA_DE_TIPO_DE_ALMACEN = {
  vendible: 'Vendible',
  noVendible: 'No vendible',
} as const;
