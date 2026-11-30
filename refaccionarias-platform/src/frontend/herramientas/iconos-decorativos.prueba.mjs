import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';

/**
 * IT-006, M-3: todo icono de la biblioteca ui que no lleva texto propio es decorativo y debe
 * declarar `aria-hidden="true"` en su plantilla. La biblioteca de iconos ya lo agrega por omisión,
 * así que una prueba sobre el DOM no detecta que se quite de la plantilla; esta revisa la fuente.
 */
export function iconosSinOcultar(texto) {
  const etiquetas = texto.match(/<svg\b[^>]*\[lucideIcon\][^>]*>/gs) ?? [];
  return etiquetas.filter(
    (e) => !/\baria-hidden\s*=\s*"true"/.test(e) && !/\baria-label(?:ledby)?\s*=/.test(e),
  );
}

describe('Iconos decorativos de ui con aria-hidden (IT-006, M-3)', () => {
  const plantillas = archivosDe(['bibliotecas/ui'], ['.html']);

  it('hay plantillas con iconos que revisar', () => {
    const con = plantillas.filter((p) => p.texto.includes('[lucideIcon]'));
    expect(con.length).toBeGreaterThan(1);
  });

  for (const p of plantillas) {
    it(`${p.ruta}: cada icono es aria-hidden o tiene nombre accesible`, () => {
      expect(iconosSinOcultar(p.texto)).toEqual([]);
    });
  }

  it('el detector marca un icono al que se le quitó aria-hidden', () => {
    expect(iconosSinOcultar('<svg [lucideIcon]="i" size="1.15em"></svg>')).toHaveLength(1);
    expect(iconosSinOcultar('<svg [lucideIcon]="i" aria-hidden="true"></svg>')).toHaveLength(0);
    expect(iconosSinOcultar('<svg [lucideIcon]="i" aria-label="Buscar"></svg>')).toHaveLength(0);
  });
});
