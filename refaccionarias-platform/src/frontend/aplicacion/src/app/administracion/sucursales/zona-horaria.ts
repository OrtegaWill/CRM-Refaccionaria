import type { OpcionSelector } from '@ui/pesados';

/** Valor del selector que significa «sin zona propia: hereda la de la empresa» (no es una zona IANA). */
export const HEREDA = '(hereda)';

/**
 * Las zonas IANA que ofrece el propio motor del navegador (no hay lista escrita a mano ni zona sugerida).
 * `null` si el motor no la da: el campo cae a texto libre y el servidor valida.
 */
export function zonasDelMotor(): readonly string[] | null {
  const f = (Intl as unknown as { supportedValuesOf?: (clave: string) => string[] })
    .supportedValuesOf;
  if (typeof f !== 'function') return null;
  try {
    const lista = [...f.call(Intl, 'timeZone')].sort((a, b) => a.localeCompare(b));
    return lista.length ? lista : null;
  } catch {
    return null;
  }
}

/** Opciones del selector: «Hereda…» primero y la zona propia actual aunque el motor no la liste. */
export function opcionesDeZona(
  zonas: readonly string[],
  etiquetaHereda: string,
  actual: string | null,
): readonly OpcionSelector[] {
  const todas = actual && !zonas.includes(actual) ? [actual, ...zonas] : zonas;
  return [
    { valor: HEREDA, etiqueta: etiquetaHereda },
    ...todas.map((z) => ({ valor: z, etiqueta: z })),
  ];
}
