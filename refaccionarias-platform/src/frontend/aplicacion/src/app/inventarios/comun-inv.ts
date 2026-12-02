/** Utilidades de las pantallas de INV (IT-030): cantidades, costos, personas y fechas. */

import { esIgual, formatearCantidad, leerDecimal } from '@nucleo/comun/decimal';

const COSTO = new Intl.NumberFormat('es-MX', {
  style: 'currency',
  currency: 'MXN',
  minimumFractionDigits: 4,
  maximumFractionDigits: 4,
});
const IMPORTE = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' });

/** Una cantidad, con hasta cuatro decimales; vacía si no hay. */
export const cantidad = (n: number | null | undefined): string =>
  n === null || n === undefined ? '' : formatearCantidad(n);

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

/** El nombre de una persona, que el servidor manda siempre como `{ id, nombre }` (DEC-129). */
export function persona(u: { readonly nombre: string } | null | undefined): string {
  return u?.nombre ?? '';
}

/** `codigo · nombre` si el servidor los manda; si no, el identificador del concepto: no se inventa ningún nombre. */
export function concepto(c: { codigo?: string; nombre?: string; conceptoId?: string }): string {
  return [c.codigo, c.nombre].filter(Boolean).join(' · ') || (c.conceptoId ?? '');
}

/**
 * Una cantidad escrita: punto decimal, hasta cuatro decimales y sin separador de miles. **La coma no se acepta**: «1,5»
 * no se lee como 15 ni como 1.5 (IT-030). `null` si no es válida.
 */
export const aCantidad = (texto: string): number | null => leerDecimal(texto);

/** Un costo unitario con hasta cuatro decimales, con la misma regla que las cantidades. */
export const aCosto = (texto: string): number | null => leerDecimal(texto);

export const MENSAJE_COMA =
  'Escribe el número con punto decimal y sin separador de miles (por ejemplo 1.5, no 1,5).';

/** El mensaje de una cantidad mal escrita: si trae coma pide el punto decimal; si no, el mensaje de la pantalla. */
export const errorDeCantidad = (texto: string, general: string): string =>
  texto.includes(',') ? MENSAJE_COMA : general;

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

const ETIQUETAS_DE_MOVIMIENTO: Readonly<Record<string, string>> = {
  entrada_compra: 'Entrada por compra',
  entrada_traspaso: 'Entrada por traspaso',
  entrada_apertura: 'Existencia inicial',
  entrada_devolucion_cliente: 'Entrada por devolución de cliente',
  entrada_ajuste: 'Ajuste de entrada',
  salida_traspaso: 'Salida por traspaso',
  salida_merma: 'Merma',
  salida_devolucion_proveedor: 'Salida por devolución a proveedor',
  salida_ajuste: 'Ajuste de salida',
  ajuste_conteo: 'Ajuste de conteo',
};

/** El tipo de movimiento en palabras; un tipo que otro módulo agregue se muestra sin inventarle un nombre. */
export function etiquetaDeMovimiento(tipo: string): string {
  const conocido = ETIQUETAS_DE_MOVIMIENTO[tipo];
  if (conocido) return conocido;
  const t = tipo.replace(/_/g, ' ');
  return t.charAt(0).toUpperCase() + t.slice(1);
}

/** Los tipos que el filtro del kardex ofrece: los del diccionario de datos que INV mismo produce. */
export const TIPOS_PARA_FILTRAR: readonly string[] = [
  'entrada_compra',
  'entrada_traspaso',
  'entrada_apertura',
  'entrada_ajuste',
  'salida_traspaso',
  'salida_merma',
  'salida_ajuste',
  'ajuste_conteo',
];

/**
 * Lo que hay escrito en el campo de un `ui-campo`, leído del elemento. Un lector de código de barras escribe en el
 * elemento y pulsa Enter: leerlo de ahí no depende de que el valor del modelo ya se haya sincronizado.
 */
export function textoDelCampo(
  campo: { nativeElement: unknown } | undefined,
  respaldo: string,
): string {
  const entrada = (campo?.nativeElement as HTMLElement | undefined)?.querySelector('input');
  return entrada ? entrada.value : respaldo;
}

/** Vacía el campo (el elemento y su modelo) para la siguiente lectura. */
export function vaciarCampo(campo: { nativeElement: unknown } | undefined): void {
  const entrada = (campo?.nativeElement as HTMLElement | undefined)?.querySelector('input');
  if (entrada) entrada.value = '';
}

/** ¿Cambió un valor opcional? `null` es «sin definir»; dos números se comparan como decimales, no como coma flotante. */
export function distintoDecimal(
  a: number | null | undefined,
  b: number | null | undefined,
): boolean {
  if (a === null || a === undefined || b === null || b === undefined)
    return (a ?? null) !== (b ?? null);
  return !esIgual(a, b);
}

/**
 * Un `core.version_obsoleta` (409) dicho para la pantalla: qué pasó, qué ya se hizo y qué sigue. Los demás errores no cambian.
 * El texto general de CORE manda recargar; aquí la pantalla ya releyó por su cuenta.
 */
export function conMensajeDeConflicto<E extends { codigo?: string; mensaje: string }>(
  error: E,
  texto: string,
): E {
  return error.codigo === 'core.version_obsoleta' ? { ...error, mensaje: texto } : error;
}
