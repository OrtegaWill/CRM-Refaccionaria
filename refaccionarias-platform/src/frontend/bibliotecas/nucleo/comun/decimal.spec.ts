import {
  aPuntos,
  comparar,
  esMayor,
  formatearCantidad,
  importeDe,
  leerDecimal,
  restar,
  sumar,
} from './decimal';

describe('Decimal de cantidades (IT-030): enteros a cuatro decimales', () => {
  it('suma y resta sin error de coma flotante', () => {
    expect(0.57 + 1).not.toBe(1.57); // el problema que se evita
    expect(sumar(0.57, 1)).toBe(1.57);
    expect(sumar(0.1, 0.2)).toBe(0.3);
    expect(restar(0.3, 0.1)).toBe(0.2);
    expect(restar(1.0001, 0.0001)).toBe(1);
  });

  it('compara con tolerancia cero en cuatro decimales: 0.1 + 0.2 no es mayor que 0.3', () => {
    expect(0.1 + 0.2 > 0.3).toBe(true); // el problema que se evita
    expect(esMayor(0.1 + 0.2, 0.3)).toBe(false);
    expect(comparar(0.3, 0.1 + 0.2)).toBe(0);
    expect(comparar(0.0001, 0.0002)).toBe(-1);
  });

  it('aPuntos redondea al entero más cercano', () => {
    expect(aPuntos(1.5699999999999998)).toBe(15700);
  });

  it('leerDecimal acepta punto y hasta cuatro decimales; rechaza la coma, los miles, el signo y cinco decimales', () => {
    expect(leerDecimal('1.5')).toBe(1.5);
    expect(leerDecimal(' 0.0001 ')).toBe(0.0001);
    expect(leerDecimal('12')).toBe(12);
    for (const malo of ['1,5', '1,500', '1,500.5', '1.5,5', '-1', '1.12345', '.5', '1.', 'a', '']) {
      expect(leerDecimal(malo), malo).toBeNull();
    }
  });

  it('P-22, L27: coma, punto y miles: «1,5» no es 15, «12,50» no es 1250 y «1.250» es uno con veinticinco', () => {
    for (const malo of ['1,5', '12,50', '1,250', '1,250.50', '1.250,50', '1.250.000', '1 250']) {
      expect(leerDecimal(malo), malo).toBeNull();
    }
    expect(leerDecimal('12.50')).toBe(12.5);
    expect(leerDecimal('1.250')).toBe(1.25);
    expect(leerDecimal('1250')).toBe(1250);
    expect(leerDecimal('1250.5')).toBe(1250.5);
  });

  it('P-22: la cantidad mostrada con separador de miles no se vuelve a leer como captura', () => {
    expect(formatearCantidad(1250)).toBe('1,250');
    expect(leerDecimal('1,250')).toBeNull();
  });

  it('el importe por cantidad se redondea a centavos con enteros grandes', () => {
    expect(importeDe(3, 0.3333)).toBe(1);
    expect(importeDe(0.5, 0.01)).toBe(0.01);
    expect(importeDe(1.5, 2.3333)).toBe(3.5);
    expect(importeDe(1000000, 9999.9999)).toBe(9999999900);
  });

  it('el formato muestra hasta cuatro decimales, no uno ni ruido', () => {
    expect(formatearCantidad(1.5699999999999998)).toBe('1.57');
    expect(formatearCantidad(1.2345)).toBe('1.2345');
    expect(formatearCantidad(1000.5)).toBe('1,000.5');
  });
});
