import { restar, sumar } from './decimal';
import {
  formatearImporte,
  importeComoTexto,
  leerImporte,
  leerPorcentaje,
  leerPrecio,
} from './importe';

describe('Importes escritos (IT-033, criterio 6; L27)', () => {
  it('un importe lleva punto decimal y hasta dos decimales', () => {
    expect(leerImporte('185.76')).toBe(185.76);
    expect(leerImporte(' 500 ')).toBe(500);
    expect(leerImporte('0.1')).toBe(0.1);
  });

  it('«1,5» no se acepta ni se vuelve 15; tampoco miles, signo ni tres decimales', () => {
    for (const t of ['1,5', '1,500.00', '-5', '1.234', '', 'abc', '1e3', '.5'])
      expect(leerImporte(t)).toBeNull();
  });

  it('P-22, L27: coma, punto y miles en importes: nunca se interpretan, se rechazan', () => {
    for (const t of [
      '12,50',
      '1,250',
      '1,250.50',
      '1.250,50',
      '1.250',
      '1.250.000',
      '1 250',
      '$12.50',
    ])
      expect(leerImporte(t), t).toBeNull();
    expect(leerImporte('12.50')).toBe(12.5);
    expect(leerImporte('1250')).toBe(1250);
    expect(leerImporte('1250.50')).toBe(1250.5);
  });

  it('P-22: precio y porcentaje rechazan coma y miles; «1.250» es uno con veinticinco', () => {
    for (const t of ['1,5', '12,50', '1,250.50', '1.250,50', '1.250.000']) {
      expect(leerPrecio(t), t).toBeNull();
      expect(leerPorcentaje(t), t).toBeNull();
    }
    expect(leerPrecio('1.250')).toBe(1.25);
    expect(leerPorcentaje('1.250')).toBe(1.25);
  });

  it('P-22: el importe como texto de captura se vuelve a leer; el mostrado con miles no', () => {
    expect(leerImporte(importeComoTexto(1250.5))).toBe(1250.5);
    expect(leerImporte('1,250.50')).toBeNull();
    expect(formatearImporte(1250.5)).toBe('$1,250.50');
  });

  it('0.1 + 0.2 cuadra al centavo con la utilidad decimal y no con +', () => {
    expect(0.1 + 0.2).not.toBe(0.3);
    expect(sumar(0.1, 0.2)).toBe(0.3);
    expect(restar(500, 314.24)).toBe(185.76);
  });

  it('un porcentaje es mayor que 0 y hasta 100', () => {
    expect(leerPorcentaje('12.5')).toBe(12.5);
    expect(leerPorcentaje('100')).toBe(100);
    for (const t of ['0', '100.01', '-1', '5,5']) expect(leerPorcentaje(t)).toBeNull();
  });

  it('un precio lleva hasta cuatro decimales y es mayor que cero', () => {
    expect(leerPrecio('19.9900')).toBe(19.99);
    for (const t of ['0', '1.23456', '1,5']) expect(leerPrecio(t)).toBeNull();
  });

  it('se muestra con dos decimales y se manda sin separador de miles', () => {
    expect(formatearImporte(1234.5)).toBe('$1,234.50');
    expect(formatearImporte(10, 'USD')).toBe('10.00 USD');
    // Un negativo lleva el signo antes del símbolo (diferencia de caja; IT-049).
    expect(formatearImporte(-2)).toBe('-$2.00');
    expect(formatearImporte(-1234.5)).toBe('-$1,234.50');
    // La pantalla no redondea: muestra los decimales que mande el servidor (DEC-136).
    expect(formatearImporte(7.6128)).toBe('$7.6128');
    expect(importeComoTexto(1234.5)).toBe('1234.50');
  });
});
