import { esMayor, leerDecimal } from './decimal';

/**
 * Importes y porcentajes escritos por una persona (IT-033). Un importe lleva dos decimales (BR-CAT-006), punto decimal y
 * sin separador de miles: **la coma no se acepta** («1,5» no es 15). Toda suma, resta y comparación pasa por
 * `decimal.ts`, nunca por `+`, `-` ni `>` directos (L27).
 */

/** Un importe con hasta dos decimales; `null` si no lo es (con coma, con signo, con más decimales o vacío). */
export function leerImporte(texto: string): number | null {
  const t = texto.trim();
  if (!/^\d+(\.\d{1,2})?$/.test(t)) return null;
  return leerDecimal(t);
}

/** Un porcentaje mayor que 0 y hasta 100, con hasta cuatro decimales; `null` si no lo es. */
export function leerPorcentaje(texto: string): number | null {
  const n = leerDecimal(texto);
  return n === null || n <= 0 || esMayor(n, 100) ? null : n;
}

/** Un precio unitario con hasta cuatro decimales y mayor que cero; `null` si no lo es. */
export function leerPrecio(texto: string): number | null {
  const n = leerDecimal(texto);
  return n === null || n <= 0 ? null : n;
}

const FORMATO = new Intl.NumberFormat('es-MX', {
  minimumFractionDigits: 2,
  // Muestra los decimales que mande el servidor (el redondeo de impuestos está por confirmar, DEC-136): la pantalla no redondea.
  maximumFractionDigits: 4,
});

/** Un importe para mostrar, con dos decimales y su moneda (`$` para MXN). */
export function formatearImporte(n: number, moneda = 'MXN'): string {
  const texto = FORMATO.format(n);
  if (moneda !== 'MXN') return `${texto} ${moneda}`;
  // El signo va antes del símbolo: «-$2.00», no «$-2.00» (una diferencia de caja negativa se leía mal; IT-049).
  return texto.startsWith('-') ? `-$${texto.slice(1)}` : `$${texto}`;
}

/** El importe como lo pide una captura: dos decimales, sin separador de miles. */
export const importeComoTexto = (n: number): string => n.toFixed(2);

export const MENSAJE_COMA =
  'Escribe el número con punto decimal y sin separador de miles (por ejemplo 1.5, no 1,5).';
