import { describe, expect, it } from 'vitest';
import {
  MENSAJE_RANGO_INVERTIDO,
  MENSAJE_RANGO_LARGO,
  MENSAJE_RANGO_OBLIGATORIO,
  validarRango,
} from './rango';

describe('Rango de bitácora (IT-020, alcance 4; SPEC-CORE-002 §5.1)', () => {
  it('el rango es obligatorio', () => {
    expect(validarRango('', '2026-12-01')).toEqual({ error: MENSAJE_RANGO_OBLIGATORIO });
    expect(validarRango('2026-12-01', '')).toEqual({ error: MENSAJE_RANGO_OBLIGATORIO });
    expect(validarRango('basura', '2026-12-01')).toEqual({ error: MENSAJE_RANGO_OBLIGATORIO });
  });

  it('no admite el orden invertido', () => {
    expect(validarRango('2026-12-02', '2026-12-01')).toEqual({ error: MENSAJE_RANGO_INVERTIDO });
  });

  it('admite 31 días (extremos incluidos) y rechaza 32', () => {
    expect('rango' in validarRango('2026-10-01', '2026-10-31')).toBe(true);
    expect(validarRango('2026-10-01', '2026-11-01')).toEqual({ error: MENSAJE_RANGO_LARGO });
    expect('rango' in validarRango('2026-12-01', '2026-12-01')).toBe(true);
  });

  it('devuelve ISO 8601 con zona: inicio del primer día y fin del último', () => {
    const v = validarRango('2026-12-01', '2026-12-03');
    if (!('rango' in v)) throw new Error('debía ser válido');
    expect(v.rango.desde).toMatch(/Z$/);
    expect(new Date(v.rango.hasta).getTime() - new Date(v.rango.desde).getTime()).toBeLessThan(
      3 * 86_400_000,
    );
  });
});
