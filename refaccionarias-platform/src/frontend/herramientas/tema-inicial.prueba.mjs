import { readFileSync } from 'node:fs';
import { JSDOM } from 'jsdom';
import { describe, expect, it } from 'vitest';
import { RAIZ } from './archivos.mjs';

/**
 * IT-006, N-1 (criterio 8): el guion en línea de index.html aplica la clase del tema guardado en
 * <html> antes de que arranque Angular. Se ejecuta el guion real de index.html en jsdom.
 */
const html = readFileSync(`${RAIZ}aplicacion/src/index.html`, 'utf8');
const servicio = readFileSync(`${RAIZ}bibliotecas/nucleo/tema/tema.servicio.ts`, 'utf8');

function guion() {
  const m = html.match(/<script>([\s\S]*?)<\/script>/);
  expect(m, 'index.html debe tener un guion en línea').not.toBeNull();
  return m[1];
}

/** Corre el guion con el almacenamiento y la preferencia del sistema dados; devuelve las clases de <html>. */
function clasesDespuesDeCorrer({ guardado, sistemaOscuro = false, almacenamientoRoto = false }) {
  const dom = new JSDOM('<!doctype html><html><head></head><body></body></html>', {
    runScripts: 'outside-only',
    url: 'http://localhost/',
  });
  const w = dom.window;
  w.matchMedia = (q) => ({ matches: q.includes('dark') && sistemaOscuro });
  if (almacenamientoRoto) {
    Object.defineProperty(w, 'localStorage', {
      get() {
        throw new Error('bloqueado');
      },
    });
  } else if (guardado !== undefined) {
    w.localStorage.setItem('plataforma.tema', guardado);
  }
  w.eval(guion());
  return Array.from(w.document.documentElement.classList);
}

describe('Tema antes del primer pintado (IT-006, N-1, criterio 8)', () => {
  it('con tema oscuro guardado, <html> trae theme-dark', () => {
    expect(clasesDespuesDeCorrer({ guardado: 'oscuro' })).toEqual(['theme-dark']);
  });

  it('el guardado manda sobre la preferencia del sistema', () => {
    expect(clasesDespuesDeCorrer({ guardado: 'claro', sistemaOscuro: true })).toEqual([
      'theme-light',
    ]);
  });

  it('sin guardado usa la preferencia del sistema', () => {
    expect(clasesDespuesDeCorrer({ sistemaOscuro: true })).toEqual(['theme-dark']);
    expect(clasesDespuesDeCorrer({ sistemaOscuro: false })).toEqual(['theme-light']);
  });

  it('un valor guardado no válido se ignora', () => {
    expect(clasesDespuesDeCorrer({ guardado: 'morado' })).toEqual(['theme-light']);
  });

  it('con el almacenamiento bloqueado no falla y usa el sistema', () => {
    expect(clasesDespuesDeCorrer({ almacenamientoRoto: true, sistemaOscuro: true })).toEqual([
      'theme-dark',
    ]);
  });

  it('usa la misma clave y las mismas clases que TemaServicio', () => {
    const clave = servicio.match(/CLAVE_TEMA\s*=\s*'([^']+)'/)[1];
    expect(guion()).toContain(`'${clave}'`);
    expect(servicio).toContain("claro: 'theme-light'");
    expect(servicio).toContain("oscuro: 'theme-dark'");
  });

  it('corre antes de que cargue Angular: en <head>, síncrono y sin módulos externos', () => {
    const cabeza = html.slice(html.indexOf('<head>'), html.indexOf('</head>'));
    expect(cabeza).toMatch(/<script>/);
    expect(html.indexOf('<script>')).toBeLessThan(html.indexOf('<app-root'));
    expect(html).not.toMatch(/<script[^>]*\b(?:async|defer|type="module")/);
    expect(html).not.toMatch(/<script[^>]*\bsrc=/);
  });
});
