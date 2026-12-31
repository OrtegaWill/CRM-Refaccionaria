// Banderas de la copia del recorrido; `taller` vale lo compilado (IT-1123).
import { describe, expect, it } from 'vitest';
import { banderasDelRecorrido } from './banderas-recorrido.mjs';

describe('banderas de la copia del recorrido', () => {
  it('IT-1123: el recorrido no decide `taller`, vale lo compilado', () => {
    for (const r of [['rediseno'], ['taller'], ['venta', 'menus']])
      expect(banderasDelRecorrido(r)).not.toHaveProperty('taller');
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
      pcConParDeClaves: true,
    });
  });
  it('IT-1128: movil enciende pcConParDeClaves y nada más (taller vale lo compilado, IT-1123)', () => {
    expect(banderasDelRecorrido(['movil'])).toEqual({
      fis: false,
      anticipos: false,
      pcConParDeClaves: true,
    });
  });
});
