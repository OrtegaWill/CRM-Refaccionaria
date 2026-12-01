import { describe, expect, it } from 'vitest';
import {
  MENSAJE_RANGO_INVERTIDO,
  MENSAJE_RANGO_LARGO,
  MENSAJE_RANGO_OBLIGATORIO,
  validarRango,
} from './rango';

describe('Rango de bitácora (IT-020, alcance 4; SPEC-CORE-002 §5.1)', () => {
  it('el rango es obligatorio', () => {
    expect(validarRango('', '2026-12-01T10:00')).toEqual({ error: MENSAJE_RANGO_OBLIGATORIO });
    expect(validarRango('2026-12-01T10:00', '')).toEqual({ error: MENSAJE_RANGO_OBLIGATORIO });
    expect(validarRango('basura', '2026-12-01T10:00')).toEqual({
      error: MENSAJE_RANGO_OBLIGATORIO,
    });
    expect(validarRango('2026-12-01', '2026-12-02T10:00')).toEqual({
      error: MENSAJE_RANGO_OBLIGATORIO,
    });
  });

  it('no admite el orden invertido', () => {
    expect(validarRango('2026-12-02T10:00', '2026-12-02T09:59')).toEqual({
      error: MENSAJE_RANGO_INVERTIDO,
    });
  });

  it('admite exactamente 31 días con hora (los dos extremos) y rechaza un minuto más', () => {
    expect('rango' in validarRango('2026-07-01T08:30', '2026-08-01T08:30')).toBe(true);
    expect(validarRango('2026-07-01T08:30', '2026-08-01T08:31')).toEqual({
      error: MENSAJE_RANGO_LARGO,
    });
    expect('rango' in validarRango('2026-12-01T10:00', '2026-12-01T10:00')).toBe(true);
  });

  it('devuelve ISO 8601 con zona y conserva la hora de cada extremo', () => {
    const v = validarRango('2026-12-01T08:15', '2026-12-03T17:45');
    if (!('rango' in v)) throw new Error('debía ser válido');
    expect(v.rango.desde).toMatch(/Z$/);
    expect(v.rango.hasta).toMatch(/Z$/);
    expect(new Date(v.rango.desde).getTime()).toBe(new Date(2026, 11, 1, 8, 15).getTime());
    expect(new Date(v.rango.hasta).getTime()).toBe(new Date(2026, 11, 3, 17, 45).getTime());
  });
});
