// IT-1150: la función de captura del manual (perfiles, PNG y texto visible) y el descubrimiento de capítulos. Sin navegador.
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { afterAll, describe, expect, it } from 'vitest';
import { capitulosPedidos, descubrirCapitulos } from './manual.mjs';
import { PERFILES, capturaManual } from './navegador/captura-manual.mjs';

const carpeta = mkdtempSync(join(tmpdir(), 'manual-'));
afterAll(() => rmSync(carpeta, { recursive: true, force: true }));

function paginaQueAnota() {
  const hecho = [];
  return {
    hecho,
    setViewportSize: async (m) => hecho.push(['medidas', m]),
    evaluate: async (f, arg) => hecho.push(['evaluar', String(f), arg]),
    waitForLoadState: async () => hecho.push(['red']),
    waitForFunction: async () => hecho.push(['cargas']),
    waitForTimeout: async () => {},
    mouse: { move: async (x, y) => hecho.push(['raton', x, y]) },
    screenshot: async (o) => hecho.push(['captura', o]),
    locator: () => ({ innerText: async () => 'Venta de mostrador' }),
  };
}

describe('captura del manual', () => {
  it('perfiles de escritorio', () => {
    expect(PERFILES).toEqual({
      escritorio: { width: 1366, height: 768 },
      'escritorio-grande': { width: 1920, height: 1080 },
    });
  });

  it('guarda el PNG y el texto visible, en claro, sin cursor y tras las cargas', async () => {
    const p = paginaQueAnota();
    const revisadas = [];
    await capturaManual(p, {
      ruta: '/venta',
      nombre: '01-venta-vacia',
      carpeta,
      revisarDesborde: async (_p, n) => revisadas.push(n),
    });
    expect(readFileSync(join(carpeta, '01-venta-vacia.txt'), 'utf8')).toBe('Venta de mostrador');
    expect(p.hecho[0]).toEqual(['medidas', { width: 1366, height: 768 }]);
    const orden = p.hecho.map((h) => h[0]);
    expect(orden.indexOf('cargas')).toBeLessThan(orden.indexOf('captura'));
    expect(p.hecho.find((h) => h[0] === 'captura')[1]).toEqual({
      path: `${carpeta}/01-venta-vacia.png`,
      animations: 'disabled',
      caret: 'hide',
    });
    expect(p.hecho.some((h) => h[0] === 'evaluar' && h[1].includes('theme-light'))).toBe(true);
    expect(p.hecho.some((h) => h[0] === 'evaluar' && h[2] === '/venta')).toBe(true);
    expect(revisadas).toEqual(['01-venta-vacia']);
  });

  it('rechaza un perfil desconocido y un nombre sin número', async () => {
    const o = { carpeta, revisarDesborde: async () => {} };
    await expect(
      capturaManual(paginaQueAnota(), { ...o, perfil: 'movil', nombre: '01-a' }),
    ).rejects.toThrow('Perfil');
    await expect(capturaManual(paginaQueAnota(), { ...o, nombre: 'venta' })).rejects.toThrow('NN-');
  });
});

describe('capítulos del recorrido manual', () => {
  it('se descubren por su guion de navegador', () => {
    for (const f of ['manual-venta.mjs', 'manual-caja.mjs', 'manual.mjs', 'captura-manual.mjs'])
      writeFileSync(join(carpeta, f), '');
    expect(descubrirCapitulos(carpeta)).toEqual(['caja', 'venta']);
  });

  it('sin opción corre todos; con ella, los pedidos; uno que no existe falla', () => {
    const hay = ['caja', 'venta'];
    expect(capitulosPedidos(['manual'], hay)).toEqual(hay);
    expect(capitulosPedidos(['manual', '--capitulo=venta'], hay)).toEqual(['venta']);
    expect(capitulosPedidos(['--capitulo', 'venta,caja'], hay)).toEqual(['venta', 'caja']);
    expect(() => capitulosPedidos(['--capitulo=otro'], hay)).toThrow('Capítulo desconocido');
  });
});
