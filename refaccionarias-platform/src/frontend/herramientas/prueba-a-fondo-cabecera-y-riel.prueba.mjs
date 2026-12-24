// Prueba a fondo del rediseño (2026-12-23), fallas que ya estaban en main: D2 (cabecera en celular), D3 (ancho de 769 a 959 px)
// y D10 (el riel esconde «Administración» sin indicio de desplazamiento). Comprueban el texto de los estilos.
import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { RAIZ } from './archivos.mjs';

const leer = (r) => readFileSync(`${RAIZ}${r}`, 'utf8');
const diseno = leer('aplicacion/src/app/cascaron/cascaron-diseno.css');
const base = leer('aplicacion/src/app/cascaron/cascaron.css');

describe('D2: en celular la cabecera no se desliza de lado: pasa a dos filas', () => {
  const celular = diseno.slice(diseno.indexOf('@media (max-width: 767px)'));
  it('la cabecera envuelve sus elementos y no se desplaza en horizontal', () => {
    const regla = celular.match(/\.barra-superior\s*\{([^}]*)\}/)?.[1] ?? '';
    expect(regla).toMatch(/flex-wrap:\s*wrap/);
    expect(regla).not.toMatch(/overflow-x:\s*auto/);
  });
  it('la fila de la cabecera crece con su contenido', () => {
    expect(celular).toMatch(/grid-template-rows:\s*auto minmax\(0, 1fr\)/);
  });
});

describe('D3: de 769 a 959 px la página no se desplaza de lado', () => {
  it('bajo el ancho mínimo del cascarón se quita el min-width', () => {
    expect(base).toMatch(/@media \(max-width: 959px\)\s*\{\s*:host\s*\{[^}]*min-width:\s*0/);
  });
});

describe('D10: el riel avisa que hay más secciones abajo', () => {
  it('lleva sombras de desplazamiento (gradientes local y scroll) con tokens', () => {
    const regla = base.match(/\n\.riel\s*\{([^}]*)\}/)?.[1] ?? '';
    expect(regla).toMatch(/background:[^;]*local/);
    expect(regla).toMatch(/background:[^;]*scroll/);
    expect(regla).not.toMatch(/#[0-9a-fA-F]{3,8}\b/);
  });
});
