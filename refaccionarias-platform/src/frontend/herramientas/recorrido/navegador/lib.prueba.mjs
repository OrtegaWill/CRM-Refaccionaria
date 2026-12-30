// IT-1229 (revisión 1): la comprobación de IT-054 en `sinDesbordeHorizontal` no cuenta un `.tabla-desplazable`
// (se desplaza de lado a propósito, diseño 2026-12), pero sí cuenta cualquier otro elemento de un diálogo que se salga.
// Página y documento falsos: `p.evaluate(fn)` corre `fn` aquí, con `document` y `getComputedStyle` de mentira.
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { afterAll, afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

// `lib.mjs` corre dentro del contenedor de Playwright: aquí no hay `playwright-core` ni `/pw/siembra.json`.
vi.mock('playwright-core', () => ({ chromium: {} }));
vi.mock('node:fs', async (original) => {
  const fs = await original();
  const leer = (ruta, ...resto) =>
    ruta === '/pw/siembra.json'
      ? JSON.stringify({ api: 'http://falso/api/v1' })
      : fs.readFileSync(ruta, ...resto);
  return { ...fs, default: { ...fs, readFileSync: leer }, readFileSync: leer };
});

const RUTA_LIB = new URL('./lib.mjs', import.meta.url);

/** Un elemento de mentira con lo que lee la comprobación. */
function elemento({
  clase = '',
  overflowX = 'visible',
  scrollWidth = 500,
  clientWidth = 500,
  scrollLeft = 0,
}) {
  const e = {
    tagName: 'DIV',
    className: clase,
    classList: { contains: (c) => clase.split(/\s+/).includes(c) },
    scrollWidth,
    clientWidth,
    scrollLeft,
    getBoundingClientRect: () => ({
      left: 0,
      right: clientWidth,
      width: clientWidth,
      top: 0,
      bottom: 10,
      height: 10,
    }),
    querySelectorAll: () => [],
    estilo: {
      overflowX,
      overflowY: 'visible',
      visibility: 'visible',
      display: 'block',
      position: 'static',
    },
  };
  return e;
}

/** Instala el documento falso: los elementos dados son el diálogo y su contenido; no hay botones. */
function documentoCon(elementos) {
  globalThis.document = {
    documentElement: { scrollWidth: 1280, clientWidth: 1280, clientHeight: 720 },
    body: {},
    querySelectorAll: (sel) => (sel === '[role=dialog], [role=dialog] *' ? elementos : []),
  };
  globalThis.getComputedStyle = (e) => e.estilo;
}

const pagina = { evaluate: async (fn, arg) => fn(arg), waitForTimeout: async () => {} };

/** Corre `sinDesbordeHorizontal` del módulo dado y devuelve los desbordes de panel anotados. */
async function lateral(lib, elementos) {
  documentoCon(elementos);
  lib.observado.desbordes.length = 0;
  await lib.sinDesbordeHorizontal(pagina, 'prueba');
  return lib.observado.desbordes.filter((d) => d.lateral);
}

const ancho = { overflowX: 'auto', scrollWidth: 933, clientWidth: 599 };

/** Casos (a) y (b): devuelve [se reporta el panel que se sale, se reporta el .tabla-desplazable]. */
async function casos(lib) {
  const a = await lateral(lib, [elemento({ clase: 'panel-cuerpo', ...ancho })]);
  const b = await lateral(lib, [
    elemento({ clase: 'panel-cuerpo' }),
    elemento({ clase: 'tabla-desplazable', ...ancho }),
  ]);
  return [a.length > 0, b.length > 0];
}

let guardado;
beforeEach(() => {
  guardado = { document: globalThis.document, getComputedStyle: globalThis.getComputedStyle };
});
afterEach(() => {
  globalThis.document = guardado.document;
  globalThis.getComputedStyle = guardado.getComputedStyle;
});

describe('sinDesbordeHorizontal: desplazamiento lateral en un diálogo (IT-054, IT-1229)', () => {
  it('(a) un elemento del diálogo que se desplaza de lado y no es .tabla-desplazable se reporta', async () => {
    const lib = await import('./lib.mjs');
    const r = await lateral(lib, [elemento({ clase: 'panel-cuerpo', ...ancho })]);
    expect(r).toHaveLength(1);
    expect(r[0].donde).toBe('prueba: desplazamiento lateral en un panel');
    expect(r[0].lateral[0]).toMatch(/^div\.panel-cuerpo 933>599/);
  });

  it('(a) también con el desplazamiento ya movido (scrollLeft) aunque el ancho quepa', async () => {
    const lib = await import('./lib.mjs');
    const r = await lateral(lib, [elemento({ clase: 'x', overflowX: 'scroll', scrollLeft: 5 })]);
    expect(r).toHaveLength(1);
  });

  it('(b) el mismo desborde en un .tabla-desplazable del diálogo no se reporta', async () => {
    const lib = await import('./lib.mjs');
    const r = await lateral(lib, [
      elemento({ clase: 'panel-cuerpo' }),
      elemento({ clase: 'tabla-desplazable otra', ...ancho }),
    ]);
    expect(r).toEqual([]);
  });

  it('sin overflow auto o scroll no se reporta (el ancho de sobra lo recorta otro)', async () => {
    const lib = await import('./lib.mjs');
    const r = await lateral(lib, [
      elemento({ clase: 'x', overflowX: 'hidden', scrollWidth: 933, clientWidth: 599 }),
    ]);
    expect(r).toEqual([]);
  });
});

describe('mutaciones de la excepción (se generan desde lib.mjs y deben morir)', () => {
  const dir = mkdtempSync(join(tmpdir(), 'it1229-'));
  afterAll(() => rmSync(dir, { recursive: true, force: true }));
  const fuente = readFileSync(RUTA_LIB, 'utf8');
  const excepcion = "!e.classList.contains('tabla-desplazable') &&";

  /** Escribe el mutante y lo importa; falla si la excepción ya no está tal cual en lib.mjs. */
  async function mutante(nombre, cambio) {
    expect(fuente.split(excepcion)).toHaveLength(2);
    const ruta = join(dir, `${nombre}.mjs`);
    writeFileSync(ruta, fuente.replace(excepcion, cambio));
    return import(pathToFileURL(ruta).href);
  }

  it('el original: (a) se reporta y (b) no', async () => {
    expect(await casos(await import('./lib.mjs'))).toEqual([true, false]);
  });

  it('M1, sin la excepción: (b) falla (el .tabla-desplazable se reporta)', async () => {
    const [a, b] = await casos(await mutante('sin-excepcion', ''));
    expect(a).toBe(true);
    expect(b).toBe(true);
  });

  it('M2, excepción ampliada a todo desborde: (a) falla (nada se reporta)', async () => {
    const [a, b] = await casos(await mutante('todo-exento', 'false &&'));
    expect(a).toBe(false);
    expect(b).toBe(false);
  });
});
