import { describe, expect, it } from 'vitest';
import {
  MENSAJE_RETROCESO,
  MENSAJE_SIGUIENTE_ENTERO,
  enteroPositivo,
  validarSiguiente,
} from './validacion';

describe('Validación de series (IT-020, alcance 7; SPEC-CORE-002 §6.2)', () => {
  it('enteroPositivo', () => {
    expect(enteroPositivo('12')).toBe(12);
    for (const malo of ['0', '-3', '1.5', 'x', '']) expect(enteroPositivo(malo)).toBeNull();
  });

  it('el siguiente nunca va hacia atrás', () => {
    expect(validarSiguiente('10', 10)).toEqual({ valor: 10 });
    expect(validarSiguiente('11', 10)).toEqual({ valor: 11 });
    expect(validarSiguiente('9', 10)).toEqual({ error: MENSAJE_RETROCESO });
    expect(validarSiguiente('x', 10)).toEqual({ error: MENSAJE_SIGUIENTE_ENTERO });
    expect(validarSiguiente('1', null)).toEqual({ valor: 1 });
  });
});
