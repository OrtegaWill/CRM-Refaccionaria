// Banderas de la copia del recorrido; `taller` vale lo compilado (IT-1123).
import { describe, expect, it } from 'vitest';
import { banderasDeLaCopia, banderasDelRecorrido } from './banderas-recorrido.mjs';
import { sinLoFiscalSinCapturar } from './rediseno.mjs';

describe('banderas de la copia del recorrido', () => {
  it('IT-1123: el recorrido no decide `taller`, vale lo compilado', () => {
    for (const r of [['rediseno'], ['taller'], ['venta', 'menus']])
      expect(banderasDelRecorrido(r)).not.toHaveProperty('taller');
  });
  it('facturacion sigue encendiendo fis y anticipos sigue siendo solo suyo', () => {
    expect(banderasDelRecorrido(['facturacion']).fis).toBe(true);
    expect(banderasDelRecorrido(['rediseno']).anticipos).toBe(false);
    expect(banderasDelRecorrido(['anticipos']).anticipos).toBe(true);
  });
  it('IT-1035: rediseno pedido solo enciende fis (recorre las pantallas de Fiscal); los demás no', () => {
    expect(banderasDelRecorrido(['rediseno']).fis).toBe(true);
    expect(banderasDelRecorrido(['venta', 'menus']).fis).toBe(false);
    expect(banderasDelRecorrido(['taller']).fis).toBe(false);
    expect(banderasDelRecorrido(['pcs']).fis).toBe(false);
  });
  it('IT-1035: en una corrida encadenada la copia es una sola: fis sigue apagada (menus y detalles-rediseno la esperan así)', () => {
    const todos = [
      'venta',
      'compras',
      'cotizaciones',
      'automotriz',
      'devoluciones',
      'menus',
      'reportes',
      'crm',
      'teclado',
      'sin-respuesta',
      'rediseno',
      'detalles-rediseno',
    ];
    expect(banderasDelRecorrido(todos).fis).toBe(false);
    expect(banderasDelRecorrido(['venta', 'rediseno']).fis).toBe(false);
    expect(banderasDelRecorrido(['rediseno', 'detalles-rediseno']).fis).toBe(false);
  });
  it('IT-1035: banderasDeLaCopia dice con qué se compiló la copia de la corrida', () => {
    banderasDelRecorrido(['rediseno']);
    expect(banderasDeLaCopia()).toMatchObject({ fis: true });
    banderasDelRecorrido(['venta', 'rediseno']);
    expect(banderasDeLaCopia()).toMatchObject({ fis: false });
    // Una copia aparte: cambiar lo devuelto no cambia lo registrado.
    banderasDeLaCopia().fis = true;
    expect(banderasDeLaCopia().fis).toBe(false);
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
  it('IT-1035: con fis, solo se descuenta lo fiscal sin capturar de la persona del rediseño', () => {
    const e422 =
      'Failed to load resource: the server responded with a status of 422 (Unprocessable Entity)';
    const v = {
      datos: {},
      respuestas404: [
        { quien: 'rediseno-escritorio', url: '/api/v1/fis/emisor' },
        { quien: 'rediseno-celular', url: '/api/v1/fis/sucursal' },
        { quien: 'rediseno-celular', url: '/api/v1/fis/emisor/certificados' },
        { quien: 'Administrativo', url: '/api/v1/fis/emisor' },
      ],
      consola: [
        { quien: 'rediseno-escritorio', texto: e422, url: '/api/v1/fis/catalogos' },
        { quien: 'rediseno-celular', texto: e422, url: '/api/v1/fis/claves-concepto/faltantes' },
        { quien: 'rediseno-celular', texto: 'pageerror: x', url: '/api/v1/fis/catalogos' },
        { quien: 'Administrador de empresa', texto: e422, url: '/api/v1/fis/catalogos' },
      ],
    };
    const { v: limpio, esperados } = sinLoFiscalSinCapturar(v);
    expect(esperados).toHaveLength(3);
    expect(limpio.respuestas404.map((x) => x.url)).toEqual([
      '/api/v1/fis/emisor/certificados',
      '/api/v1/fis/emisor',
    ]);
    expect(limpio.consola.map((x) => x.quien)).toEqual([
      'rediseno-celular',
      'rediseno-celular',
      'Administrador de empresa',
    ]);
    // Lo observado no se toca.
    expect(v.respuestas404).toHaveLength(4);
  });
});
