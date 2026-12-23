import { describe, expect, it } from 'vitest';
import {
  PARES_HOVER,
  PARES_SOBRE_PRIMARIO,
  PARES_TEXTO_GRANDE,
  PARES_TEXTO,
  contraste,
  leerTokens,
} from './tokens.mjs';

const MINIMO = 4.5; // WCAG 2.x AA, texto normal (NFR-USA-05)
const temas = leerTokens();

describe('Contraste de tokens.css (IT-002, criterio 4; NFR-USA-05)', () => {
  for (const modo of ['claro', 'oscuro']) {
    describe(`modo ${modo}`, () => {
      for (const [texto, fondo] of PARES_TEXTO) {
        it(`${texto} sobre ${fondo} supera ${MINIMO}:1`, () => {
          const t = temas[modo][texto];
          const f = temas[modo][fondo];
          expect(t, `falta el token --${texto}`).toBeDefined();
          expect(f, `falta el token --${fondo}`).toBeDefined();
          expect(contraste(t, f)).toBeGreaterThanOrEqual(MINIMO);
        });
      }
      for (const [texto, fondo] of PARES_SOBRE_PRIMARIO) {
        it(`${texto} sobre ${fondo} supera ${MINIMO}:1`, () => {
          expect(contraste(temas[modo][texto], temas[modo][fondo])).toBeGreaterThanOrEqual(MINIMO);
        });
      }
      for (const [texto, fondo] of PARES_HOVER) {
        it(`${texto} sobre ${fondo} supera ${MINIMO}:1 (SC-005)`, () => {
          expect(contraste(temas[modo][texto], temas[modo][fondo])).toBeGreaterThanOrEqual(MINIMO);
        });
      }
      for (const [texto, fondo] of PARES_TEXTO_GRANDE) {
        it(`${texto} sobre ${fondo} supera 3:1 (texto grande, WCAG 1.4.3)`, () => {
          expect(contraste(temas[modo][texto], temas[modo][fondo])).toBeGreaterThanOrEqual(3);
        });
      }
      it('el fondo del hover primario se distingue de la superficie (3:1, WCAG 1.4.11)', () => {
        expect(
          contraste(temas[modo]['primary-hover'], temas[modo]['surface']),
        ).toBeGreaterThanOrEqual(3);
      });
      it('el anillo de foco supera 3:1 sobre la superficie (componente de interfaz, WCAG 1.4.11)', () => {
        expect(contraste(temas[modo]['focus'], temas[modo]['surface'])).toBeGreaterThanOrEqual(3);
      });
    });
  }

  it('la prueba detecta un color alterado: un --text-3 muy claro falla', () => {
    const roto = temas.claro['text-3'];
    expect(roto).toBeDefined();
    expect(contraste('#B0B5BD', temas.claro['surface'])).toBeLessThan(MINIMO);
  });

  it('un cambio en el archivo hace fallar el par: se altera el texto del css y se vuelve a leer', async () => {
    const { readFileSync } = await import('node:fs');
    const { RUTA_TOKENS } = await import('./tokens.mjs');
    const css = readFileSync(RUTA_TOKENS, 'utf8').replace(
      '--text-3: #5B6470;',
      '--text-3: #B0B5BD;',
    );
    const alterado = leerTokens(css);
    expect(contraste(alterado.claro['text-3'], alterado.claro['surface'])).toBeLessThan(MINIMO);
  });
});

describe('Valores de contraste de SC-005', () => {
  // Diseño 2026-12 (paleta naranja del prototipo): antes 8.41, 5.77 y 3.08.
  it('on-primary/primary-hover: 6.64 claro y 5.29 oscuro; primary-hover oscuro/surface 3.09', () => {
    const r = (m, a, b) => contraste(temas[m][a], temas[m][b]).toFixed(2);
    console.log('claro on-primary/primary-hover', r('claro', 'on-primary', 'primary-hover'));
    console.log('oscuro on-primary/primary-hover', r('oscuro', 'on-primary', 'primary-hover'));
    console.log('oscuro primary-hover/surface', r('oscuro', 'primary-hover', 'surface'));
    expect(r('claro', 'on-primary', 'primary-hover')).toBe('6.64');
    expect(r('oscuro', 'on-primary', 'primary-hover')).toBe('5.29');
    expect(r('oscuro', 'primary-hover', 'surface')).toBe('3.09');
  });
});

describe('Medidas de estructura de tokens.css (IT-002, criterio 9)', () => {
  it('barra superior 56 px (diseño 2026-12), riel 76 px y barra de estado 30 px (diseno-interfaz.md §3.3)', async () => {
    const { readFileSync } = await import('node:fs');
    const { RUTA_TOKENS } = await import('./tokens.mjs');
    const css = readFileSync(RUTA_TOKENS, 'utf8');
    expect(css).toMatch(/--topbar-height:\s*56px;/);
    expect(css).toMatch(/--rail-width:\s*76px;/);
    expect(css).toMatch(/--statusbar-height:\s*30px;/);
  });
});
