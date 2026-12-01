import type { Parametro } from '@nucleo/control';

/** Mensajes de la validación del cliente: dicen lo mismo que el 422 del servidor, antes de enviarlo. */
export const MENSAJE_VALOR_VACIO = 'Escribe un valor.';
export const MENSAJE_NO_ENTERO = 'Escribe un número entero, sin decimales.';
export const MENSAJE_NO_NUMERO = 'Escribe un número válido.';
export const MENSAJE_NO_ES_OPCION = 'Elige una de las opciones de la lista.';
export const mensajeMinimo = (m: number) => `El valor no puede ser menor que ${m}.`;
export const mensajeMaximo = (m: number) => `El valor no puede ser mayor que ${m}.`;

export type ResultadoDeValidacion = { readonly valor: unknown } | { readonly error: string };

/**
 * Convierte lo escrito en el valor tipado de un parámetro y valida tipo y rango (CP-CORE-54; el
 * servidor sigue siendo la autoridad con 422 `tipo_invalido` y `fuera_de_rango`). Los lógicos llegan
 * como `'true'` o `'false'`.
 */
export function validarValorDeParametro(
  p: Pick<Parametro, 'tipo' | 'opciones' | 'minimo' | 'maximo'>,
  texto: string,
): ResultadoDeValidacion {
  const t = texto.trim();
  switch (p.tipo) {
    case 'logico':
      if (t === 'true') return { valor: true };
      if (t === 'false') return { valor: false };
      return { error: MENSAJE_VALOR_VACIO };
    case 'texto':
      return t ? { valor: t } : { error: MENSAJE_VALOR_VACIO };
    case 'lista':
      if (!t) return { error: MENSAJE_VALOR_VACIO };
      return (p.opciones ?? []).includes(t) ? { valor: t } : { error: MENSAJE_NO_ES_OPCION };
    case 'entero':
    case 'decimal': {
      if (!t) return { error: MENSAJE_VALOR_VACIO };
      if (!/^-?\d+(?:\.\d+)?$/.test(t)) return { error: MENSAJE_NO_NUMERO };
      const n = Number(t);
      if (p.tipo === 'entero' && !Number.isInteger(n)) return { error: MENSAJE_NO_ENTERO };
      if (p.minimo !== null && p.minimo !== undefined && n < p.minimo)
        return { error: mensajeMinimo(p.minimo) };
      if (p.maximo !== null && p.maximo !== undefined && n > p.maximo)
        return { error: mensajeMaximo(p.maximo) };
      return { valor: n };
    }
  }
}

/** El valor de un parámetro como texto de un campo (los lógicos como `'true'` o `'false'`). */
export function valorComoTexto(valor: unknown): string {
  if (valor === null || valor === undefined) return '';
  return String(valor);
}
