import { registerLocaleData } from '@angular/common';
import localeEsMx from '@angular/common/locales/es-MX';
import { LOCALE_ID, Provider } from '@angular/core';

/** Configuración regional de México (IT-002, N-2). */
export const LOCALIDAD = 'es-MX';
export const MONEDA = 'MXN';

/** Datos de es-MX para los pipes de Angular y `LOCALE_ID` en es-MX. Va en `providers` de la aplicación. */
export function provideFormatoMexico(): Provider[] {
  registerLocaleData(localeEsMx, LOCALIDAD);
  return [{ provide: LOCALE_ID, useValue: LOCALIDAD }];
}

/** Importe en pesos: `$1,234.50`. El servidor manda decimales con dos cifras; aquí solo se presentan. */
export function formatearMoneda(valor: number, moneda: string = MONEDA): string {
  return new Intl.NumberFormat(LOCALIDAD, { style: 'currency', currency: moneda }).format(valor);
}

export function formatearNumero(valor: number, decimales = 0): string {
  return new Intl.NumberFormat(LOCALIDAD, {
    minimumFractionDigits: decimales,
    maximumFractionDigits: decimales,
  }).format(valor);
}

/** Fecha corta, `30/11/2026`. Acepta el texto ISO 8601 del servidor. */
export function formatearFecha(valor: Date | string): string {
  return new Intl.DateTimeFormat(LOCALIDAD, { dateStyle: 'short' }).format(new Date(valor));
}

/** Fecha y hora, `30/11/2026, 14:05`, en 24 horas. */
export function formatearFechaHora(valor: Date | string): string {
  return new Intl.DateTimeFormat(LOCALIDAD, {
    dateStyle: 'short',
    timeStyle: 'short',
    hour12: false,
  }).format(new Date(valor));
}
