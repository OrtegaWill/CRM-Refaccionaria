/**
 * Aritmética decimal de cantidades e importes (IT-030). Las cantidades llevan hasta cuatro decimales (SC-013) y un
 * número de coma flotante no las representa bien: 0.57 + 1 da 1.5699999999999998 y 0.1 + 0.2 es mayor que 0.3. Aquí todo
 * se hace con enteros a cuatro decimales (un «punto» es una diezmilésima), sin dependencias. **Toda suma, resta,
 * comparación y formato de cantidades en inventarios pasa por estas funciones**, nunca por `+`, `-` ni `>` directos.
 */

/** Diezmilésimas por unidad. */
const ESCALA = 10_000;

/** El número como entero de diezmilésimas, redondeado al más cercano (absorbe el error de la coma flotante). */
export const aPuntos = (n: number): number => Math.round(n * ESCALA);

/** Un entero de diezmilésimas como número, con el redondeo exacto de la división. */
export const dePuntos = (p: number): number => p / ESCALA;

/** Normaliza al valor decimal de cuatro decimales más cercano: `1.5699999999999998` es `1.57`. */
export const normalizar = (n: number): number => dePuntos(aPuntos(n));

export const sumar = (a: number, b: number): number => dePuntos(aPuntos(a) + aPuntos(b));
export const restar = (a: number, b: number): number => dePuntos(aPuntos(a) - aPuntos(b));

/** -1, 0 o 1. */
export function comparar(a: number, b: number): -1 | 0 | 1 {
  const x = aPuntos(a);
  const y = aPuntos(b);
  return x < y ? -1 : x > y ? 1 : 0;
}

export const esIgual = (a: number, b: number): boolean => comparar(a, b) === 0;
export const esMayor = (a: number, b: number): boolean => comparar(a, b) > 0;
export const esMenor = (a: number, b: number): boolean => comparar(a, b) < 0;

/**
 * Una cantidad escrita: dígitos, y punto decimal con uno a cuatro decimales. **La coma no se acepta** (ni «1,5» ni
 * «1,500»): «1,5» no puede volverse 15. Devuelve `null` si no es una cantidad válida.
 */
export function leerDecimal(texto: string): number | null {
  const t = texto.trim();
  const m = /^(\d+)(?:\.(\d{1,4}))?$/.exec(t);
  if (!m) return null;
  const decimales = (m[2] ?? '').padEnd(4, '0');
  const puntos = Number(m[1]) * ESCALA + Number(decimales);
  return Number.isSafeInteger(puntos) ? dePuntos(puntos) : null;
}

/**
 * El importe de una cantidad por un costo unitario, redondeado a centavos (mitad hacia arriba) con enteros grandes: no
 * pasa por la coma flotante.
 */
export function importeDe(cantidad: number, costoUnitario: number): number {
  const producto = BigInt(aPuntos(cantidad)) * BigInt(aPuntos(costoUnitario)); // diezmilésimas al cuadrado
  const signo = producto < 0n ? -1n : 1n;
  const abs = producto < 0n ? -producto : producto;
  const centavos = (abs + 500_000n) / 1_000_000n; // 10^8 → 10^2, redondeo a la mitad hacia arriba
  return Number(signo * centavos) / 100;
}

const FORMATO = new Intl.NumberFormat('es-MX', { maximumFractionDigits: 4 });

/** La cantidad para mostrar, con hasta cuatro decimales y sin ruido de coma flotante. */
export const formatearCantidad = (n: number): string => FORMATO.format(normalizar(n));
