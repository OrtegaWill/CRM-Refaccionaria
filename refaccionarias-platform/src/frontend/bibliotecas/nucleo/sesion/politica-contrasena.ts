import type { CuerpoError } from './sesion.tipos';

/**
 * Guía de la política de contraseña en el cliente (IT-019, DEC-085, SC-008): de 4 a 8 caracteres.
 * Es una GUÍA: el texto de ayuda y la validación de largo antes de enviar. La autoridad es el servidor
 * (IT-015, `OpcionesDeSesion`), que además revisa que no contenga el nombre de acceso, que no sea
 * común y que no repita la actual o la anterior; si cambia sus topes, el servidor manda y esta guía se ajusta.
 */
export const POLITICA_CONTRASENA = { minimo: 4, maximo: 8 } as const;

/** Texto de ayuda para quien escribe una contraseña nueva. */
export const AYUDA_CONTRASENA = `De ${POLITICA_CONTRASENA.minimo} a ${POLITICA_CONTRASENA.maximo} caracteres, sin tu nombre de acceso y que no sea una contraseña común.`;

/** Mensaje de largo fuera de la guía, o `null` si el largo está dentro. */
export function errorDeLargoDeContrasena(contrasena: string): string | null {
  const n = contrasena.length;
  return n >= POLITICA_CONTRASENA.minimo && n <= POLITICA_CONTRASENA.maximo
    ? null
    : `La contraseña debe tener de ${POLITICA_CONTRASENA.minimo} a ${POLITICA_CONTRASENA.maximo} caracteres.`;
}

/** Motivo de cada regla de la política de contraseña, por el código que trae `detalle` (IT-015). */
const MOTIVOS_DE_POLITICA: Readonly<Record<string, string>> = {
  largo: `no tiene el largo permitido (de ${POLITICA_CONTRASENA.minimo} a ${POLITICA_CONTRASENA.maximo} caracteres)`,
  'contiene-usuario': 'contiene el nombre de acceso',
  comun: 'es demasiado común',
  repetida: 'es igual a la actual o a la anterior',
};

/**
 * Motivos de la política de contraseña: el servidor manda el código de cada regla incumplida en
 * `detalle[].mensaje`; se traducen aquí. Un código que no se conoce se descarta (no se muestra texto ajeno).
 */
export function motivosDePolitica(cuerpo: CuerpoError | null): string[] {
  const detalle = cuerpo?.detalle;
  if (!Array.isArray(detalle)) return [];
  const vistos = new Set<string>();
  for (const d of detalle) {
    const motivo = typeof d?.mensaje === 'string' ? MOTIVOS_DE_POLITICA[d.mensaje] : undefined;
    if (motivo) vistos.add(motivo);
  }
  return [...vistos];
}
