import { mkdirSync, mkdtempSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { revisarSalida } from './salida.mjs';

function salida(archivos) {
  const dir = mkdtempSync(join(tmpdir(), 'salida-'));
  for (const [nombre, texto] of Object.entries(archivos)) {
    const ruta = join(dir, nombre);
    mkdirSync(join(ruta, '..'), { recursive: true });
    writeFileSync(ruta, texto);
  }
  return dir;
}

const buena = {
  'index.html': '<html><link rel="stylesheet" href="styles.css"></html>',
  'styles.css': '@font-face{src:url("./media/a.woff2")} @font-face{src:url("./media/b.woff2")}',
  'main.js': 'console.log(1)',
  'media/a.woff2': 'x',
  'media/b.woff2': 'x',
};

describe('Revisión de la salida de producción (IT-002, criterios 8 y 11)', () => {
  it('una salida sana no tiene problemas', () => {
    expect(revisarSalida(salida(buena))).toEqual([]);
  });
  it('detecta una fuente cargada de Google Fonts en el css', () => {
    const p = revisarSalida(
      salida({
        ...buena,
        'styles.css': '@import url("https://fonts.googleapis.com/css2?family=Inter");',
      }),
    );
    expect(p.some((x) => x.includes('fonts.googleapis.com'))).toBe(true);
  });
  it('detecta un recurso externo en el html', () => {
    const p = revisarSalida(
      salida({ ...buena, 'index.html': '<link href="https://ejemplo.mx/f.css">' }),
    );
    expect(p.length).toBeGreaterThan(0);
  });
  it('detecta la página de muestra en el paquete', () => {
    const p = revisarSalida(salida({ ...buena, 'main.js': 'title:"Muestra del Design System"' }));
    expect(p.some((x) => x.includes('muestra'))).toBe(true);
  });
  it('detecta el token de terminal de desarrollo en el paquete (IT-012, criterio 9)', () => {
    const p = revisarSalida(
      salida({
        ...buena,
        'main.js': 'tokenTerminal:"token-ficticio-de-terminal-de-desarrollo-0001"',
      }),
    );
    expect(p.some((x) => x.includes('configuración de desarrollo'))).toBe(true);
  });
  it('detecta el archivo de entorno de desarrollo aunque cambie el token', () => {
    const p = revisarSalida(salida({ ...buena, 'main.js': '// entorno.desarrollo.ts' }));
    expect(p.some((x) => x.includes('configuración de desarrollo'))).toBe(true);
  });
  it('detecta que faltan las fuentes incluidas', () => {
    const { 'media/a.woff2': _a, 'media/b.woff2': _b, ...sinFuentes } = buena;
    expect(revisarSalida(salida(sinFuentes)).some((x) => x.includes('fuentes'))).toBe(true);
  });
  it('avisa si no se ha compilado', () => {
    expect(revisarSalida(join(tmpdir(), 'no-existe-salida'))).not.toEqual([]);
  });
});
