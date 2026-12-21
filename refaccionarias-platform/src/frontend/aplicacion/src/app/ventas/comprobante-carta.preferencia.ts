import type { FormatoDeImpresion } from './impresion';

/** Clave de la preferencia de formato del comprobante, por equipo (DEC-294). Es una preferencia visual, no un secreto. */
export const CLAVE_FORMATO_COMPROBANTE = 'plataforma.comprobante.formato';

/** El formato guardado en este equipo; 80 si no hay nada o el almacenamiento falla. */
export function leerFormatoGuardado(): FormatoDeImpresion {
  try {
    const v = globalThis.localStorage?.getItem(CLAVE_FORMATO_COMPROBANTE);
    return v === 'carta' || v === '58' || v === '80' ? v : '80';
  } catch {
    return '80';
  }
}

/** Guarda la preferencia; si el almacenamiento falla no se rompe nada y el formato vale solo en esta vista. */
export function guardarFormato(f: FormatoDeImpresion): void {
  try {
    globalThis.localStorage?.setItem(CLAVE_FORMATO_COMPROBANTE, f);
  } catch {
    // Sin almacenamiento la preferencia no se guarda.
  }
}
