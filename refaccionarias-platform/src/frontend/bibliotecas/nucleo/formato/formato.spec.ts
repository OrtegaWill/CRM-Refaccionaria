import { CurrencyPipe, DatePipe } from '@angular/common';
import { LOCALE_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  LOCALIDAD,
  formatearFecha,
  formatearFechaHora,
  formatearMoneda,
  formatearNumero,
  provideFormatoMexico,
} from './formato';

describe('Formato de México (IT-012; IT-002, N-2)', () => {
  it('LOCALE_ID es es-MX', () => {
    TestBed.configureTestingModule({ providers: [provideFormatoMexico()] });
    expect(TestBed.inject(LOCALE_ID)).toBe('es-MX');
    expect(LOCALIDAD).toBe('es-MX');
  });

  it('los pipes de Angular usan el formato de México', () => {
    TestBed.configureTestingModule({ providers: [provideFormatoMexico(), CurrencyPipe, DatePipe] });
    expect(TestBed.inject(CurrencyPipe).transform(1234.5, 'MXN', 'symbol-narrow')).toBe(
      '$1,234.50',
    );
    expect(TestBed.inject(DatePipe).transform(new Date(2026, 10, 30), 'shortDate')).toBe(
      '30/11/26',
    );
  });

  it('moneda en pesos con coma de millares y dos decimales', () => {
    expect(formatearMoneda(1234567.5)).toBe('$1,234,567.50');
    expect(formatearMoneda(0)).toBe('$0.00');
    expect(formatearMoneda(-15.2)).toMatch(/^-\$15\.20$/);
  });

  it('número con los decimales pedidos', () => {
    expect(formatearNumero(12345.678, 2)).toBe('12,345.68');
    expect(formatearNumero(7)).toBe('7');
  });

  it('fecha día/mes/año y hora de 24 horas', () => {
    expect(formatearFecha(new Date(2026, 10, 30, 14, 5))).toBe('30/11/26');
    expect(formatearFechaHora(new Date(2026, 10, 30, 14, 5))).toMatch(/^30\/11\/26,? 14:05$/);
    expect(formatearFecha('2026-12-01T10:00:00')).toBe('01/12/26');
  });
});
