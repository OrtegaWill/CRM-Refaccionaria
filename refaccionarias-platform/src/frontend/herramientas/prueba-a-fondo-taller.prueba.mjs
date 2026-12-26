// Prueba a fondo del rediseño (2026-12-23): D4 (folios del Tablero de taller) y D8 («Siguiente» en Recibir unidad).
import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { RAIZ } from './archivos.mjs';

const leer = (r) => readFileSync(`${RAIZ}${r}`, 'utf8');

describe('D4: los folios del Tablero de taller (a.enlace-accion) llevan el color de enlace del tema', () => {
  it('a.enlace-accion usa --primary-text, sin hex', () => {
    const css = leer('aplicacion/src/styles.css');
    const regla = css.match(/a\.enlace-accion[^{}]*\{([^}]*)\}/)?.[1] ?? '';
    expect(regla).toMatch(/color:\s*var\(--primary-text\)/);
    expect(regla).not.toMatch(/#[0-9a-fA-F]{3,8}\b/);
  });
});

describe('D8: en «Recibir unidad» el botón «Siguiente» queda centrado', () => {
  it('la fila de navegación del asistente centra sus botones', () => {
    expect(leer('aplicacion/src/app/taller/recepcion.ts')).toMatch(
      /class="acciones acciones-asistente"[^>]*aria-label="Navegación del asistente"/,
    );
    expect(leer('aplicacion/src/app/taller/estilos.css')).toMatch(
      /\.acciones-asistente\s*\{[^}]*justify-content:\s*center/,
    );
  });
});
