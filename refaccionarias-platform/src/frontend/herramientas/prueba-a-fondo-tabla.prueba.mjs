// Prueba a fondo del rediseño (2026-12-23): D1, D5 y D12. Comprueban el texto de los estilos y de la tabla: no hay navegador.
import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { RAIZ } from './archivos.mjs';

const leer = (r) => readFileSync(`${RAIZ}${r}`, 'utf8');

describe('D1: la columna «Acciones» de ui-tabla no mide solo 96 px', () => {
  it('sin ancho propio, «acciones» reserva 4 × --space-12 como mínimo', () => {
    expect(leer('bibliotecas/ui/tabla/tabla.ts')).toMatch(
      /c\.minimo \?\? \(c\.clave === 'acciones' \? 4 : 2\)/,
    );
  });
});

describe('D5: el encabezado fijo de la tabla queda bajo la barra inferior', () => {
  it('su z-index es menor que --z-barras', () => {
    expect(leer('bibliotecas/ui/tabla/tabla.css')).toMatch(
      /\.envoltura-encabezado\s*\{[^}]*z-index:\s*calc\(var\(--z-barras\) - 1\)/,
    );
  });
});

describe('D12: el botón de calendario muestra su foco', () => {
  const css = leer('aplicacion/src/app/administracion/compartido/campo-fecha.css');
  it('el campo nativo (el que recibe el foco) lleva contorno con --focus', () => {
    expect(css).toMatch(
      /\.calendario input:focus-visible\s*\{[^}]*outline:\s*2px solid var\(--focus\)/,
    );
  });
});
