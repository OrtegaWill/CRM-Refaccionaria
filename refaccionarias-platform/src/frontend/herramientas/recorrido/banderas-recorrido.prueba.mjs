// Banderas de la copia del recorrido; `taller` vale lo compilado (IT-1123).
import { describe, expect, it } from 'vitest';
import {
  CAPITULOS_CON_PC,
  banderasDelRecorrido,
  capitulosDelArgumento,
  manualConPc,
} from './banderas-recorrido.mjs';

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
  describe('IT-1406 (AC-1406-1): manual enciende pcConParDeClaves solo con --capitulo administracion', () => {
    const conPc = (argv) => banderasDelRecorrido(['manual'], argv).pcConParDeClaves;
    it('con exactamente administracion, la enciende (y nada más)', () => {
      expect(banderasDelRecorrido(['manual'], ['manual', '--capitulo', 'administracion'])).toEqual({
        fis: false,
        anticipos: false,
        pcConParDeClaves: true,
      });
      // Repetido o con espacios es la misma lista de un capítulo (como la lee `capitulosPedidos`).
      expect(conPc(['manual', '--capitulo', ' administracion,administracion '])).toBe(true);
      expect(conPc(['manual', '--capturas', '/tmp/x', '--capitulo', 'administracion'])).toBe(true);
    });
    it('sin --capitulo, con otra lista o con otro capítulo, la deja apagada', () => {
      for (const argv of [
        [],
        ['manual'],
        ['manual', '--capturas', '/tmp/x'],
        ['manual', '--capitulo', 'administracion,caja'],
        ['manual', '--capitulo', 'caja,administracion'],
        ['manual', '--capitulo', 'caja'],
        ['manual', '--capitulo', 'ventas'],
        ['manual', '--capitulo'],
        ['manual', '--capitulo', '--capturas', 'administracion'],
        ['manual', 'administracion'],
      ])
        expect(conPc(argv), argv.join(' ')).toBe(false);
    });
    it('la mutación «encender para todo manual» muere: sin capítulo queda apagada', () => {
      expect(conPc(['manual'])).toBe(false);
      expect(manualConPc(['manual'])).toBe(false);
    });
    it('--capitulo administracion no enciende nada en los demás recorridos', () => {
      const argv = ['--capitulo', 'administracion'];
      for (const r of [
        ['rediseno'],
        ['venta', 'menus'],
        ['taller'],
        ['facturacion'],
        ['anticipos'],
      ])
        expect(banderasDelRecorrido(r, argv).pcConParDeClaves, r.join(',')).toBe(false);
      for (const r of [['pcs'], ['equipo'], ['movil']])
        expect(banderasDelRecorrido(r, argv).pcConParDeClaves, r.join(',')).toBe(true);
      expect(banderasDelRecorrido(['facturacion'], argv).fis).toBe(true);
    });
    it('pcs, equipo y movil siguen encendiéndola con cualquier argumento', () => {
      for (const r of ['pcs', 'equipo', 'movil']) {
        expect(banderasDelRecorrido([r], []).pcConParDeClaves).toBe(true);
        expect(banderasDelRecorrido([r], ['--capitulo', 'caja']).pcConParDeClaves).toBe(true);
      }
    });
    it('IT-1407 (AC-1407-1): con exactamente primeros-pasos también la enciende; con otra lista, no', () => {
      expect(conPc(['manual', '--capitulo', 'primeros-pasos'])).toBe(true);
      expect(conPc(['manual', '--capitulo', 'primeros-pasos,primeros-pasos'])).toBe(true);
      for (const argv of [
        ['manual'],
        ['manual', '--capitulo', 'primeros-pasos,caja'],
        ['manual', '--capitulo', 'caja,primeros-pasos'],
        ['manual', '--capitulo', 'administracion,primeros-pasos'],
        ['manual', 'primeros-pasos'],
      ])
        expect(conPc(argv), argv.join(' ')).toBe(false);
      // Lo de IT-1406 sigue igual.
      expect(conPc(['manual', '--capitulo', 'administracion'])).toBe(true);
      expect(
        banderasDelRecorrido(['rediseno'], ['--capitulo', 'primeros-pasos']).pcConParDeClaves,
      ).toBe(false);
    });
    it('la lista del argumento se lee como en manual.mjs', () => {
      expect(CAPITULOS_CON_PC).toEqual(['administracion', 'primeros-pasos']);
      expect(capitulosDelArgumento(['manual'])).toBe(null);
      expect(capitulosDelArgumento(['--capitulo', 'a, b,a'])).toEqual(['a', 'b']);
    });
  });
});
