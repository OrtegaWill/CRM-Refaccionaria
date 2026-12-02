/**
 * Lo que se autoriza, en palabras (IT-029). El servidor nombra cada acción con el permiso que la autoriza
 * (`cat.precio.autorizar`); a la persona se le dice qué es, no el código. Una acción que aún no tiene texto se muestra
 * con su código, para que nunca quede en blanco ni se invente un significado.
 */
const TEXTOS: Readonly<Record<string, string>> = {
  'cat.precio.autorizar': 'Precio bajo el costo',
  'ven.descuento.autorizar': 'Descuento fuera de política',
  'ven.devolucion.autorizar': 'Devolución',
  'ven.cancelacion.autorizar': 'Cancelación',
  'inv.ajuste.autorizar': 'Ajuste de inventario',
  'inv.negativo.autorizar': 'Salida sin existencia',
  'inv.traspaso.autorizar': 'Traspaso de inventario',
  'com.compra.autorizar': 'Compra',
};

/** «Precio bajo el costo» para `cat.precio.autorizar`; el propio código si no hay texto. */
export function textoDeAccion(codigo: string): string {
  return TEXTOS[codigo] ?? codigo;
}
