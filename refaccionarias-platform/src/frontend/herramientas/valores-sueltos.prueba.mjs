import { describe, expect, it } from 'vitest';
import { readFileSync } from 'node:fs';
import { RAIZ, archivosDe } from './archivos.mjs';
import {
  buscarValoresSueltos,
  variablesDeclaradas,
  variablesSinToken,
} from './valores-sueltos.mjs';

const CARPETAS = ['aplicacion', 'bibliotecas'];

describe('Sin valores visuales sueltos fuera de tokens.css (IT-002, criterio 7)', () => {
  const css = archivosDe(CARPETAS, ['.css']).filter((a) => !a.ruta.endsWith('tokens/tokens.css'));
  const html = archivosDe(CARPETAS, ['.html']);
  const ts = archivosDe(CARPETAS, ['.ts']);

  it('hay archivos que revisar', () => {
    expect(css.length).toBeGreaterThan(5);
    expect(html.length).toBeGreaterThan(0);
  });

  for (const [tipo, lista] of [
    ['css', css],
    ['html', html],
    ['ts', ts],
  ]) {
    for (const archivo of lista) {
      it(`${archivo.ruta} no escribe colores, tamaños ni sombras a mano`, () => {
        expect(buscarValoresSueltos(archivo.texto, tipo)).toEqual([]);
      });
    }
  }

  describe('el detector encuentra cada tipo de valor suelto', () => {
    const casos = [
      ['a { color: #fff; }', 'css', 'hexadecimal'],
      ['a { background: #1F4FD1; }', 'css', 'hexadecimal'],
      ['a { color: rgba(0, 0, 0, .5); }', 'css', 'función de color'],
      ['a { color: white; }', 'css', 'color con nombre'],
      ['a { padding: 14px; }', 'css', 'tamaño'],
      ['a { font-size: 1rem; }', 'css', 'tamaño'],
      ['a { box-shadow: 0 1px 2px black; }', 'css', 'sombra'],
      ['a { box-shadow: 0 0 0 3px var(--focus-soft); }', 'css', 'sombra'],
      ['<div style="color: #112233">x</div>', 'html', 'hexadecimal'],
      ['<div style="margin: 10px">x</div>', 'html', 'tamaño'],
      ["const c = '#AABBCC';", 'ts', 'hexadecimal'],
      ['<div style="color: #fff">x</div>', 'html', 'hexadecimal'],
      ['<div style="border: 1px solid #abc">x</div>', 'html', 'hexadecimal'],
      ['<div [style.color]="\'#fff\'">x</div>', 'html', 'hexadecimal'],
      ['<div [ngStyle]="{ color: \'#f0a\' }">x</div>', 'html', 'hexadecimal'],
      ["const c = '#fff';", 'ts', 'hexadecimal'],
      ['const c = "#abcd";', 'ts', 'hexadecimal'],
      ['const e = { color: `#f00` };', 'ts', 'hexadecimal'],
    ];
    for (const [texto, tipo, esperado] of casos) {
      it(`marca ${tipo}: ${texto}`, () => {
        const r = buscarValoresSueltos(texto, tipo);
        expect(r.length).toBeGreaterThan(0);
        expect(r.some((h) => h.problema.includes(esperado))).toBe(true);
      });
    }

    const permitidos = [
      ['a { color: var(--text); padding: 0 var(--space-4); }', 'css'],
      ['a { border: 1px solid var(--border); outline: 2px solid var(--focus); }', 'css'],
      ['a { box-shadow: 0 0 0 var(--space-1) var(--focus-soft); }', 'css'],
      ['a { box-shadow: var(--shadow-card); }', 'css'],
      ['@media (min-width: 768px) { a { display: block; } }', 'css'],
      ['/* color: #fff en un comentario */ a { color: var(--text); }', 'css'],
      ['<input #entrada />', 'html'],
      ['<input #abc />', 'html'],
      ['<button #add (click)="x()">a</button>', 'html'],
      ['class A { #fab = 1; f() { return this.#fab; } }', 'ts'],
      ['<svg size="1.15em"></svg>', 'html'],
    ];
    for (const [texto, tipo] of permitidos) {
      it(`permite ${tipo}: ${texto}`, () => {
        expect(buscarValoresSueltos(texto, tipo)).toEqual([]);
      });
    }
  });
});

describe('Todo var(--x) sale de tokens.css o se declara en el mismo archivo (IT-916)', () => {
  const tokens = variablesDeclaradas(
    readFileSync(`${RAIZ}bibliotecas/ui/tokens/tokens.css`, 'utf8'),
  );
  // La pone ui-tabla desde su plantilla (columnas de la rejilla): no es un estilo.
  const permitidas = new Set(['--plantilla']);
  const archivos = archivosDe(CARPETAS, ['.css', '.html', '.ts']);

  it('tokens.css declara los tokens', () => {
    expect(tokens.has('--text')).toBe(true);
    expect(tokens.has('--z-tabla-encabezado')).toBe(true);
    expect(tokens.has('--tracking-label')).toBe(true);
  });

  for (const archivo of archivos) {
    it(`${archivo.ruta} solo usa variables que existen`, () => {
      expect(variablesSinToken(archivo.texto, tokens, permitidas)).toEqual([]);
    });
  }

  describe('el detector', () => {
    const t = new Set(['--text', '--space-1']);
    it('marca una variable que no es token ni local', () => {
      expect(variablesSinToken('a { color: var(--text-1); }', t)).toHaveLength(1);
      expect(variablesSinToken('a { z-index: var(--capa-1); }', t)).toHaveLength(1);
      expect(
        variablesSinToken('a { outline: 2px solid var(--focus-ring, currentColor); }', t),
      ).toHaveLength(1);
    });
    it('acepta tokens, variables locales, la lista blanca y comentarios', () => {
      expect(variablesSinToken('a { color: var(--text); padding: var(--space-1); }', t)).toEqual(
        [],
      );
      expect(variablesSinToken(':host { --ancho: 1px; } a { width: var(--ancho); }', t)).toEqual(
        [],
      );
      expect(
        variablesSinToken(
          'a { grid-template-columns: var(--plantilla); }',
          t,
          new Set(['--plantilla']),
        ),
      ).toEqual([]);
      expect(variablesSinToken('/* var(--viejo) */ a { color: var(--text); }', t)).toEqual([]);
    });
  });
});
