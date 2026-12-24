// Prueba a fondo del rediseño (2026-12-23): D4 y D6. Comprueban el texto de los estilos: no hay navegador.
import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { RAIZ } from './archivos.mjs';

const leer = (r) => readFileSync(`${RAIZ}${r}`, 'utf8');

describe('D4: los enlaces sin estilo no quedan azul del navegador en tema oscuro', () => {
  it('un enlace sin clase toma el color de enlace del tema (token, sin hex)', () => {
    const css = leer('aplicacion/src/styles.css');
    const regla = css.match(/a:not\(\[class\]\)[^{}]*\{([^}]*)\}/)?.[1] ?? '';
    expect(regla).toMatch(/color:\s*var\(--primary-text\)/);
    expect(regla).not.toMatch(/#[0-9a-fA-F]{3,8}\b/);
  });
});

describe('D6: el h3 de sección de los paneles mide 15 px / 600 como el resto', () => {
  it('`.seccion h3` usa --text-heading, no --text-title', () => {
    const css = leer('aplicacion/src/app/administracion/compartido/estilos.css');
    const regla = css.match(/\.seccion h3\s*\{([^}]*)\}/)?.[1] ?? '';
    expect(regla).toMatch(/font:\s*var\(--text-heading\)/);
  });
});
