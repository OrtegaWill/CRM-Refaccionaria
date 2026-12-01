import { existsSync } from 'node:fs';
import { isAbsolute } from 'node:path';
import { describe, expect, it } from 'vitest';
import { archivosDe, RAIZ } from './archivos.mjs';
import { conBarras, rutaDe } from './rutas.mjs';

describe('Rutas portables entre Windows y Linux (IT-019, NFR-COM-02)', () => {
  it('rutaDe devuelve una ruta nativa, absoluta y existente (sin "/C:/" inicial en Windows)', () => {
    const r = rutaDe('./rutas.mjs', import.meta.url);
    expect(isAbsolute(r)).toBe(true);
    expect(existsSync(r)).toBe(true);
    expect(r).not.toMatch(/^[\\/][A-Za-z]:/);
  });

  it('conBarras normaliza separadores de Windows', () => {
    expect(conBarras('bibliotecas\\ui\\index.ts')).toBe('bibliotecas/ui/index.ts');
    expect(conBarras('bibliotecas/ui/index.ts')).toBe('bibliotecas/ui/index.ts');
  });

  it('archivosDe da rutas relativas con "/" y la raíz existe', () => {
    expect(existsSync(RAIZ)).toBe(true);
    const rutas = archivosDe(['bibliotecas'], ['.ts']).map((a) => a.ruta);
    expect(rutas).toContain('bibliotecas/ui/index.ts');
    expect(rutas.some((r) => r.includes('\\'))).toBe(false);
  });
});
