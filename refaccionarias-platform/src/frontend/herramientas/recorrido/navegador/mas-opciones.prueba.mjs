// F6 (prueba a fondo): el guion de menús por rol vuelve a abrir las pantallas que quedaron en «Más opciones».
import { describe, expect, it } from 'vitest';
import { abrirSubseccion, opcionesDeMas } from './mas-opciones.mjs';

/** Página falsa: pestañas visibles, opciones en «Más opciones» y registro de clics. */
function paginaFalsa(pestanas, mas) {
  const clics = [];
  let abierto = false;
  const enlaces = (lista, donde) => (opts) => {
    const re = opts?.hasText;
    const sel = lista.filter((t) => !re || re.test(t));
    return {
      count: async () => sel.length,
      first: () => ({
        isVisible: async () => (donde === 'mas' ? abierto : true),
        click: async () => {
          clics.push(`${donde}:${sel[0]}`);
          abierto = false;
        },
        waitFor: async () => {},
      }),
      isVisible: async () => (donde === 'mas' ? abierto : true),
      evaluateAll: async (fn) => fn(lista.map((t) => ({ textContent: ` ${t} ` }))),
      waitFor: async () => {},
      click: async () => {
        clics.push(`${donde}:${sel[0]}`);
        abierto = false;
      },
    };
  };
  const boton = {
    count: async () => (mas.length ? 1 : 0),
    first: () => ({
      click: async () => {
        abierto = true;
        clics.push('abrir-mas');
      },
    }),
  };
  return {
    clics,
    keyboard: { press: async () => (abierto = false) },
    waitForTimeout: async () => {},
    locator: (sel, opts) => {
      if (sel.includes('data-mas-opciones')) return boton;
      if (sel === '[data-menu-mas]') return { waitFor: async () => {} };
      if (sel.startsWith('[data-menu-mas] a')) return enlaces(mas, 'mas')(opts);
      return enlaces(pestanas, 'pestana')(opts);
    },
  };
}

describe('guion de menús: «Más opciones»', () => {
  it('lee los títulos de «Más opciones» y los abre desde ahí, no como pestaña', async () => {
    const p = paginaFalsa(['Buscar partes'], ['Impuestos', 'Precios']);
    expect(await opcionesDeMas(p)).toEqual(['Impuestos', 'Precios']);
    await abrirSubseccion(p, 'Precios');
    expect(p.clics).toContain('mas:Precios');
  });
  it('una pestaña visible se abre directamente', async () => {
    const p = paginaFalsa(['Buscar partes'], ['Impuestos']);
    await abrirSubseccion(p, 'Buscar partes');
    expect(p.clics).toEqual(['pestana:Buscar partes']);
  });
  it('una sección sin «Más opciones» no tiene opciones extra', async () => {
    expect(await opcionesDeMas(paginaFalsa(['A'], []))).toEqual([]);
  });
});
