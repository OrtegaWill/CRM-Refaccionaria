import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { RAIZ, archivosDe } from './archivos.mjs';

/** DEC-076 (A): las capas salen de tokens; ningún `z-index` es un número suelto. */
const tokens = readFileSync(`${RAIZ}bibliotecas/ui/tokens/tokens.css`, 'utf8');
const capa = (nombre) => Number(tokens.match(new RegExp(`${nombre}:\\s*(\\d+)`))?.[1]);

describe('Escala de capas (DEC-076, IT-012)', () => {
  it('superposición < notificación < bloqueo', () => {
    expect(capa('--z-superposicion')).toBe(1000);
    expect(capa('--z-notificacion')).toBe(1100);
    expect(capa('--z-bloqueo')).toBe(1200);
  });

  const css = archivosDe(['bibliotecas', 'aplicacion/src'], ['.css']).filter(
    (a) => !a.ruta.endsWith('tokens/tokens.css'),
  );
  it('hay hojas de estilo que revisar', () => {
    expect(css.length).toBeGreaterThan(10);
  });
  for (const a of css) {
    it(`${a.ruta} no escribe z-index con un número`, () => {
      expect(a.texto).not.toMatch(/z-index:\s*-?\d/);
    });
  }
  it('el overlay del CDK usa --z-superposicion y el bloqueo, --z-bloqueo', () => {
    const estilos = readFileSync(`${RAIZ}aplicacion/src/styles.css`, 'utf8');
    expect(estilos).toMatch(/\.cdk-overlay-container\s*\{[^}]*z-index:\s*var\(--z-superposicion\)/);
    const bloqueo = readFileSync(`${RAIZ}aplicacion/src/app/bloqueo/pantalla-bloqueo.css`, 'utf8');
    expect(bloqueo).toMatch(/z-index:\s*var\(--z-bloqueo\)/);
  });
});
