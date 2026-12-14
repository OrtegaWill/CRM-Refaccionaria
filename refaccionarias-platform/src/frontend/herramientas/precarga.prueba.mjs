// IT-615 (SPEC-SYN-005 T-01): lista de precarga y sello del trabajador de servicio.
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { afterEach, describe, expect, it } from 'vitest';
import { calcularPrecarga, generarPrecarga, MARCA_DE_HUELLA } from './precarga.mjs';

const carpetas = [];
afterEach(() => {
  for (const c of carpetas.splice(0)) rmSync(c, { recursive: true, force: true });
});

/** Una salida de compilación ficticia, con un fragmento de carga diferida y una fuente en subcarpeta. */
function salida(extra = {}) {
  const c = mkdtempSync(join(tmpdir(), 'precarga-'));
  carpetas.push(c);
  mkdirSync(join(c, 'media'));
  const archivos = {
    'index.html': '<base href="/"><script src="main-AAA.js"></script>',
    'main-AAA.js': 'import("./chunk-DIFERIDO.js")',
    'chunk-DIFERIDO.js': 'export const pantalla = 1;',
    'styles-BBB.css': 'body{}',
    'media/inter-latin.woff2': 'fuente',
    'favicon.ico': 'icono',
    'banderas.json': '{"fis":true}',
    'main-AAA.js.map': '{}',
    'sw.js': `const HUELLA = '${MARCA_DE_HUELLA}';`,
    ...extra,
  };
  for (const [n, t] of Object.entries(archivos)) writeFileSync(join(c, n), t);
  return c;
}

describe('Precarga del trabajador de servicio (IT-615, SPEC-SYN-005 T-01)', () => {
  it('lista todos los archivos de la salida, también los de carga diferida y los de subcarpetas', () => {
    const { archivos } = calcularPrecarga(salida());
    expect(archivos).toEqual([
      'chunk-DIFERIDO.js',
      'favicon.ico',
      'index.html',
      'main-AAA.js',
      'media/inter-latin.woff2',
      'styles-BBB.css',
    ]);
  });

  it('no precarga el trabajador, su lista, banderas.json (D4) ni los mapas', () => {
    const c = salida();
    generarPrecarga(c);
    const { archivos } = calcularPrecarga(c);
    for (const n of ['sw.js', 'precarga.json', 'banderas.json', 'main-AAA.js.map'])
      expect(archivos).not.toContain(n);
  });

  it('la huella cambia con el contenido de cualquier archivo, también un fragmento diferido', () => {
    const a = calcularPrecarga(salida()).huella;
    const b = calcularPrecarga(
      salida({ 'chunk-DIFERIDO.js': 'export const pantalla = 2;' }),
    ).huella;
    expect(a).toMatch(/^[0-9a-f]{20}$/);
    expect(b).not.toBe(a);
    expect(calcularPrecarga(salida()).huella).toBe(a);
  });

  it('la huella cambia si solo cambia el trabajador', () => {
    const a = calcularPrecarga(salida()).huella;
    const b = calcularPrecarga(
      salida({ 'sw.js': `// otra\nconst HUELLA = '${MARCA_DE_HUELLA}';` }),
    );
    expect(b.huella).not.toBe(a);
  });

  it('escribe precarga.json y sella sw.js con la misma huella; sellar dos veces falla', () => {
    const c = salida();
    const { huella, archivos } = generarPrecarga(c);
    expect(JSON.parse(readFileSync(join(c, 'precarga.json'), 'utf8'))).toEqual({
      huella,
      archivos,
    });
    const sw = readFileSync(join(c, 'sw.js'), 'utf8');
    expect(sw).toBe(`const HUELLA = '${huella}';`);
    expect(() => generarPrecarga(c)).toThrow(/marca/);
  });

  it('sin index.html no hay precarga', () => {
    const c = salida();
    rmSync(join(c, 'index.html'));
    expect(() => calcularPrecarga(c)).toThrow(/index\.html/);
  });
});
