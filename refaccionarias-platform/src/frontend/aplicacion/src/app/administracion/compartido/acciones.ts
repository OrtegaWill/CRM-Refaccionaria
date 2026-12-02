/**
 * Lo que se autoriza, en palabras (IT-029). El servidor nombra cada acción con el permiso que la autoriza
 * (`cat.precio.autorizar`); a la persona se le dice qué es, no el código. Solo están las acciones que el servidor
 * declara hoy; una desconocida se dice con un texto genérico, nunca con su código.
 */
const TEXTOS: Readonly<Record<string, string>> = {
  'cat.precio.autorizar': 'Precio bajo el costo',
};

export const TEXTO_DE_ACCION_DESCONOCIDA = 'Otra acción que necesita autorización';

/** «Precio bajo el costo» para `cat.precio.autorizar`; un texto genérico si no se conoce. */
export function textoDeAccion(codigo: string): string {
  return TEXTOS[codigo] ?? TEXTO_DE_ACCION_DESCONOCIDA;
}
