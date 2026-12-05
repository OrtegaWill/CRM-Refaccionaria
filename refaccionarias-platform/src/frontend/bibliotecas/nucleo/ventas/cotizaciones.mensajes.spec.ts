import { MENSAJES_COTIZACION } from './cotizaciones.mensajes';

/** SPEC-VEN-002 §5.1 (IT-325): «ya creada» dice lo que pasó con el envío y qué hacer; no afirma que la cotización esté «registrada» con el contenido de la pantalla. */
describe('MENSAJES_COTIZACION: ven.cotizacion.ya_creada (IT-325)', () => {
  const texto = MENSAJES_COTIZACION['ven.cotizacion.ya_creada'];

  it('dice que ya existe con otro contenido', () => {
    expect(texto).toContain('ya existe con otro contenido');
  });

  it('dice que lo enviado no quedó guardado', () => {
    expect(texto).toContain('no quedó guardado');
  });

  it('indica dónde revisar lo que sí está guardado', () => {
    expect(texto).toContain('Cotizaciones');
  });

  it('no afirma que la cotización esté registrada con lo de pantalla', () => {
    expect(texto).not.toContain('ya estaba registrada');
    expect(texto).not.toContain('quedó guardada');
  });

  it('no muestra el código ni datos internos', () => {
    expect(texto).not.toContain('ven.cotizacion.ya_creada');
    expect(texto).not.toMatch(/\d|\$/);
  });
});
