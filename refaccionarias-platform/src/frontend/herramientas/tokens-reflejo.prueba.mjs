import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { RAIZ } from './archivos.mjs';

/** SC-006: los números que el TypeScript necesita reflejan sus tokens y deben cambiar juntos. */
const tokens = readFileSync(`${RAIZ}bibliotecas/ui/tokens/tokens.css`, 'utf8');
const altoFila = readFileSync(`${RAIZ}bibliotecas/ui/tabla/alto-fila.ts`, 'utf8');
const valor = (nombre) => tokens.match(new RegExp(`${nombre}:\\s*(\\d+)px`))?.[1];

describe('Tokens de SC-006', () => {
  it('existen con los valores del Design System', () => {
    expect(valor('--control-search')).toBe('52');
    expect(valor('--control-search-sm')).toBe('34');
    expect(valor('--panel-width')).toBe('400');
    expect(valor('--row-height')).toBe('36');
  });

  it('ALTO_FILA_BASE refleja --row-height', () => {
    expect(altoFila).toContain(`ALTO_FILA_BASE = ${valor('--row-height')};`);
  });
});
