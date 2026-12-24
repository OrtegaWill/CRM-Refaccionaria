import { validarPeriodo } from './campo-fecha';

/** Validación de periodos (diseño 2026-12, pedido de Will): fecha real, en orden y, si se pide, sin pasar de hoy. */
describe('validarPeriodo', () => {
  it('vacío o completo y en orden se puede consultar', () => {
    expect(validarPeriodo('', '').valido).toBe(true);
    expect(validarPeriodo('2026-12-18', '2026-12-19').valido).toBe(true);
    expect(validarPeriodo('2026-12-18', '2026-12-18').valido).toBe(true);
  });

  it('a medias no consulta pero tampoco marca error mientras se escribe', () => {
    const r = validarPeriodo('2026-1', '');
    expect(r.valido).toBe(false);
    expect(r.desde).toBeNull();
  });

  it('una fecha imposible o con otros caracteres marca error junto al campo', () => {
    expect(validarPeriodo('2026-02-31', '').desde).toContain('fecha real');
    expect(validarPeriodo('', '18/12/2026').hasta).toContain('fecha real');
  });

  it('«Hasta» antes de «Desde» marca error y lo dice en el aviso', () => {
    const r = validarPeriodo('2026-12-20', '2026-12-19');
    expect(r.valido).toBe(false);
    expect(r.hasta).toContain('no puede ser antes');
    expect(r.aviso).toContain('no puede ser antes');
  });

  it('con hoy, una fecha posterior marca error', () => {
    const r = validarPeriodo('', '2026-12-24', '2026-12-23');
    expect(r.valido).toBe(false);
    expect(r.hasta).toContain('después de hoy (2026-12-23)');
    expect(validarPeriodo('', '2026-12-23', '2026-12-23').valido).toBe(true);
  });
});
