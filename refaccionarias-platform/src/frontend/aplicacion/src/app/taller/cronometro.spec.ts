import { duracion, segundosTrabajados } from './cronometro';

describe('Cronómetro con la hora del servidor (SPEC-TAL-003 §6.1 puntos 4 y 8)', () => {
  const DESDE = '2026-12-06T10:00:00Z';

  it('suma lo cerrado y el tramo abierto hasta la hora del servidor', () => {
    const hora = Date.parse('2026-12-06T11:30:00Z');
    expect(segundosTrabajados(10, DESDE, hora)).toBe(6000);
    expect(duracion(6000)).toBe('1:40:00');
  });

  it('sin hora del servidor o sin tramo abierto solo cuenta lo guardado, y nunca resta', () => {
    expect(segundosTrabajados(5, DESDE, null)).toBe(300);
    expect(segundosTrabajados(5, null, Date.now())).toBe(300);
    expect(segundosTrabajados(0, DESDE, Date.parse('2026-12-06T09:00:00Z'))).toBe(0);
  });
});
