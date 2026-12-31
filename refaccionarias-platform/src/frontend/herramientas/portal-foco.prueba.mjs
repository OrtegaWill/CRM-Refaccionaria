import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';

/**
 * IT-1033: el foco visible del portal usa el token `--focus` de `tokens.css`. `--focus-ring` no
 * existe en ningún archivo, y con él el contorno caía a `currentColor` (IT-910, punto 5).
 */

/** Reglas `…:focus-visible { … }` del texto, con su cuerpo. */
export function reglasDeFoco(texto) {
  return [...texto.matchAll(/[^{}]*:focus-visible[^{}]*\{([^}]*)\}/g)].map((m) => m[1]);
}

/** Cuerpos de foco con `outline` que no toman el color de `var(--focus)`. */
export function contornosSinToken(texto) {
  return reglasDeFoco(texto).filter(
    (cuerpo) => /\boutline\s*:/.test(cuerpo) && !/\boutline\s*:[^;]*var\(--focus\)/.test(cuerpo),
  );
}

describe('Foco visible del portal (IT-1033)', () => {
  const archivos = archivosDe(['bibliotecas/portal'], ['.ts', '.css', '.html']);

  it('hay archivos del portal que revisar', () => {
    expect(archivos.length).toBeGreaterThan(0);
  });

  it('ningún archivo del portal usa --focus-ring, que no es token', () => {
    const con = archivos.filter((a) => a.texto.includes('--focus-ring')).map((a) => a.ruta);
    expect(con).toEqual([]);
  });

  it('todo :focus-visible con outline usa var(--focus)', () => {
    const malos = archivos
      .map((a) => ({ ruta: a.ruta, malos: contornosSinToken(a.texto) }))
      .filter((a) => a.malos.length > 0)
      .map((a) => a.ruta);
    expect(malos).toEqual([]);
  });

  it('las cinco pantallas que tenían el token roto ahora tienen su contorno con var(--focus)', () => {
    const nombres = [
      'auditoria',
      'politica-de-precios',
      'altas-urgentes',
      'versiones',
      'publicar-version',
    ];
    for (const n of nombres) {
      const a = archivos.find((x) => x.ruta.endsWith(`bibliotecas/portal/pantallas/${n}.ts`));
      expect(a, n).toBeDefined();
      expect(
        reglasDeFoco(a.texto).some((c) => /outline\s*:[^;]*var\(--focus\)/.test(c)),
        n,
      ).toBe(true);
    }
  });

  it('el detector marca un contorno con otro color y acepta el del token', () => {
    expect(
      contornosSinToken('h2:focus-visible { outline: 2px solid var(--focus-ring, currentColor); }'),
    ).toHaveLength(1);
    expect(contornosSinToken('h2:focus-visible { outline: 2px solid currentColor; }')).toHaveLength(
      1,
    );
    expect(
      contornosSinToken(
        'h2:focus-visible { outline: 2px solid var(--focus); outline-offset: 2px; }',
      ),
    ).toEqual([]);
    expect(contornosSinToken('a:focus-visible { text-decoration: underline; }')).toEqual([]);
  });
});
