import { describe, expect, it } from 'vitest';
import {
  MENSAJE_NO_ENTERO,
  MENSAJE_NO_ES_OPCION,
  MENSAJE_NO_NUMERO,
  MENSAJE_VALOR_VACIO,
  mensajeMaximo,
  mensajeMinimo,
  validarValorDeParametro,
} from './validacion';

const entero = { tipo: 'entero', minimo: 0, maximo: 100 } as const;

describe('Validación de parámetros en el cliente (IT-020, alcance 5; CP-CORE-54)', () => {
  it('entero: tipo y rango', () => {
    expect(validarValorDeParametro(entero, '50')).toEqual({ valor: 50 });
    expect(validarValorDeParametro(entero, '5.5')).toEqual({ error: MENSAJE_NO_ENTERO });
    expect(validarValorDeParametro(entero, 'abc')).toEqual({ error: MENSAJE_NO_NUMERO });
    expect(validarValorDeParametro(entero, '')).toEqual({ error: MENSAJE_VALOR_VACIO });
    expect(validarValorDeParametro(entero, '-1')).toEqual({ error: mensajeMinimo(0) });
    expect(validarValorDeParametro(entero, '101')).toEqual({ error: mensajeMaximo(100) });
    expect(validarValorDeParametro(entero, '0')).toEqual({ valor: 0 });
    expect(validarValorDeParametro(entero, '100')).toEqual({ valor: 100 });
  });

  it('decimal, lógico, texto y lista', () => {
    expect(validarValorDeParametro({ tipo: 'decimal' }, '2.75')).toEqual({ valor: 2.75 });
    expect(validarValorDeParametro({ tipo: 'logico' }, 'true')).toEqual({ valor: true });
    expect(validarValorDeParametro({ tipo: 'logico' }, 'false')).toEqual({ valor: false });
    expect(validarValorDeParametro({ tipo: 'logico' }, '')).toEqual({ error: MENSAJE_VALOR_VACIO });
    expect(validarValorDeParametro({ tipo: 'texto' }, ' hola ')).toEqual({ valor: 'hola' });
    expect(validarValorDeParametro({ tipo: 'texto' }, '  ')).toEqual({
      error: MENSAJE_VALOR_VACIO,
    });
    const lista = { tipo: 'lista', opciones: ['a', 'b'] } as const;
    expect(validarValorDeParametro(lista, 'a')).toEqual({ valor: 'a' });
    expect(validarValorDeParametro(lista, 'z')).toEqual({ error: MENSAJE_NO_ES_OPCION });
  });
});
