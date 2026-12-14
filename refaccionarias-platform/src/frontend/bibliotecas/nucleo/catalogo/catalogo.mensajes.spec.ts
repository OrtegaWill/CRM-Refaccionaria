import { MENSAJES_CAT } from './catalogo.mensajes';

describe('MENSAJES_CAT (IT-343, BR-CAT-007)', () => {
  it('BR-CAT-007 explica en español que una lista con precios no cambia de forma', () => {
    expect(MENSAJES_CAT['cat.lista.impuesto_no_modificable']).toBe(
      'La lista ya tiene precios: no se puede cambiar si incluyen impuesto. Crea otra lista.',
    );
  });
  it('IT-600 BR-CAT-003: sin política y fuera de política se explican en español', () => {
    expect(MENSAJES_CAT['cat.precio_sucursal.sin_politica']).toContain('política');
    expect(MENSAJES_CAT['cat.precio_sucursal.fuera_de_politica']).toContain('rango');
  });
});
