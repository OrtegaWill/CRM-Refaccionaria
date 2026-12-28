// F1: el recorrido del rediseño recorre Taller y necesita su bandera encendida en la copia del recorrido.
import { describe, expect, it } from 'vitest';
import { banderasDelRecorrido } from './banderas-recorrido.mjs';

describe('banderas de la copia del recorrido', () => {
  it('rediseno enciende taller (Taller está en su guion)', () => {
    expect(banderasDelRecorrido(['rediseno']).taller).toBe(true);
  });
  it('taller solo se enciende para rediseno y para el recorrido de taller', () => {
    expect(banderasDelRecorrido(['taller']).taller).toBe(true);
    expect(banderasDelRecorrido(['venta', 'menus']).taller).toBe(false);
  });
  it('facturacion y anticipos siguen siendo solo suyos', () => {
    expect(banderasDelRecorrido(['rediseno'])).toMatchObject({ fis: false, anticipos: false });
    expect(banderasDelRecorrido(['facturacion']).fis).toBe(true);
    expect(banderasDelRecorrido(['anticipos']).anticipos).toBe(true);
  });
  it('IT-1072: pcConParDeClaves solo se enciende para pcs', () => {
    expect(banderasDelRecorrido(['pcs']).pcConParDeClaves).toBe(true);
    expect(banderasDelRecorrido(['venta', 'rediseno']).pcConParDeClaves).toBe(false);
    expect(banderasDelRecorrido(['taller']).pcConParDeClaves).toBe(false);
  });
  it('IT-1075: equipo también enciende pcConParDeClaves, y nada más que lo suyo', () => {
    expect(banderasDelRecorrido(['equipo'])).toEqual({
      fis: false,
      anticipos: false,
      taller: false,
      pcConParDeClaves: true,
    });
  });
  it('IT-1128: movil enciende pcConParDeClaves y nada más', () => {
    expect(banderasDelRecorrido(['movil'])).toEqual({
      fis: false,
      anticipos: false,
      taller: false,
      pcConParDeClaves: true,
    });
  });
});
