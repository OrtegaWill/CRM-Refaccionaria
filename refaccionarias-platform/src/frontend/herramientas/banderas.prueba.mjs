import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { existsSync } from 'node:fs';
import { archivosDe } from './archivos.mjs';
import { rutaDe } from './rutas.mjs';

// IT-019: `ng test` compila con la configuración de desarrollo, que sustituye entorno.ts por
// entorno.desarrollo.ts; por eso el archivo de producción se vigila leyendo su texto.
const leer = (n) => readFileSync(rutaDe(`../aplicacion/src/app/${n}`, import.meta.url), 'utf8');

describe('Banderas de los entornos (IT-019, IT-024)', () => {
  it('entorno.ts (producción): PC con par de claves y CORE-002 y terCat encendidas', () => {
    const t = leer('entorno.ts');
    expect(t).toMatch(/^\s*contrasenaInicialGeneradaPorServidor:\s*true\b/m);
    expect(t).toMatch(/^\s*verificarParaDesbloquear:\s*true\b/m);
    expect(t).toMatch(/^\s*pcConParDeClaves:\s*true\b/m);
    expect(t).toMatch(/^\s*core002:\s*true\b/m);
    expect(t).toMatch(/^\s*terCat:\s*true\b/m);
    expect(t).not.toMatch(/^\s*terCat:\s*false\b/m);
    // IT-031 integrada: INV encendida.
    expect(t).toMatch(/^\s*inv:\s*true\b/m);
    // IT-054: catálogo automotriz y devoluciones encendidos, tras los recorridos contra el servidor real.
    expect(t).toMatch(/^\s*aut:\s*true\b/m);
    // IT-052: ventas y caja, compras, crédito y cotizaciones encendidas.
    for (const b of ['venPos', 'com', 'fin', 'cotizaciones'])
      expect(t).toMatch(new RegExp(`^\\s*${b}:\\s*true\\b`, 'm'));
    expect(t).toMatch(/^\s*devoluciones:\s*true\b/m);
    // IT-057: reportes encendida, tras el recorrido contra el servidor real.
    expect(t).toMatch(/^\s*rep:\s*true\b/m);
    // IT-078: seguimiento (CRM) encendido, tras el recorrido contra el servidor real.
    expect(t).toMatch(/^\s*crm:\s*true\b/m);
    expect(t).not.toMatch(/^\s*crm:\s*false\b/m);
    // IT-073: facturación apagada hasta tener PAC y valores del contador.
    expect(t).toMatch(/^\s*fis:\s*false\b/m);
    expect(t).not.toMatch(/^\s*fis:\s*true\b/m);
    // IT-171 (DEC-204, D-05): anticipos encendidos en producción.
    expect(t).toMatch(/^\s*anticipos:\s*true\b/m);
    expect(t).not.toMatch(/^\s*anticipos:\s*false\b/m);
    // Sin el token de desarrollo en producción: la PC entra con su par de claves.
    expect(t).toMatch(/tokenTerminal:\s*null/);
  });
  it('entorno.desarrollo.ts: core002 encendida, pcConParDeClaves apagada, terCat encendida', () => {
    const t = leer('entorno.desarrollo.ts');
    expect(t).toMatch(/^\s*contrasenaInicialGeneradaPorServidor:\s*true\b/m);
    expect(t).toMatch(/^\s*verificarParaDesbloquear:\s*true\b/m);
    expect(t).toMatch(/^\s*pcConParDeClaves:\s*false\b/m);
    expect(t).toMatch(/^\s*core002:\s*true\b/m);
    expect(t).toMatch(/^\s*terCat:\s*true\b/m);
    expect(t).toMatch(/^\s*inv:\s*true\b/m);
    expect(t).toMatch(/^\s*aut:\s*true\b/m);
    for (const b of ['venPos', 'com', 'fin', 'cotizaciones'])
      expect(t).toMatch(new RegExp(`^\\s*${b}:\\s*true\\b`, 'm'));
    expect(t).toMatch(/^\s*devoluciones:\s*true\b/m);
    expect(t).toMatch(/^\s*rep:\s*true\b/m);
    // IT-078: seguimiento (CRM) encendido, tras el recorrido contra el servidor real.
    expect(t).toMatch(/^\s*crm:\s*true\b/m);
    expect(t).not.toMatch(/^\s*crm:\s*false\b/m);
    expect(t).toMatch(/^\s*fis:\s*false\b/m);
    expect(t).not.toMatch(/^\s*fis:\s*true\b/m);
  });
});

// IT-061 (SPEC-CRM-001 §6.1, «No sale por otro lado»): el trabajador de servicio no conserva respuestas de `/crm`.
const aRegex = (glob) =>
  new RegExp(
    '^' +
      glob
        .replace(/[.+^${}()|[\]\\]/g, '\\$&')
        .replace(/\*\*/g, '\u0000')
        .replace(/\*/g, '[^/]*')
        .replace(/\u0000/g, '.*') +
      '$',
  );
/** ¿Alguno de los patrones de `ngsw-config.json` cubre una ruta de CRM? */
export const cubreCrm = (patrones) =>
  patrones.some(
    (p) => aRegex(p).test('/api/v1/crm/tareas') || aRegex(p).test('/api/v1/crm/interacciones'),
  );

describe('CRM y el trabajador de servicio (IT-061)', () => {
  it('la comprobación distingue lo que cubre /crm de lo que no (literales propios)', () => {
    expect(cubreCrm(['/api/**'])).toBe(true);
    expect(cubreCrm(['/api/v1/crm/**'])).toBe(true);
    expect(cubreCrm(['/api/v1/ter/**', '/index.html'])).toBe(false);
  });
  it('ningún grupo de ngsw-config.json cubre /api/v1/crm', () => {
    const ruta = rutaDe('../aplicacion/ngsw-config.json', import.meta.url);
    if (!existsSync(ruta)) return; // sin trabajador de servicio no hay nada que conservar
    const config = JSON.parse(readFileSync(ruta, 'utf8'));
    const urls = [...(config.dataGroups ?? []), ...(config.assetGroups ?? [])].flatMap(
      (g) => g.urls ?? [],
    );
    expect(cubreCrm(urls)).toBe(false);
  });
  it('el código de CRM no usa caches ni el trabajador de servicio', () => {
    const fuentes = archivosDe(['aplicacion/src/app/crm', 'bibliotecas/nucleo/crm'], ['.ts']);
    expect(fuentes.length).toBeGreaterThan(5);
    for (const f of fuentes)
      expect(f.texto, f.ruta).not.toMatch(/\bcaches\b|serviceWorker|ngsw|CacheStorage/);
  });
});

// IT-1123 (DEC-336): el taller va encendido en los dos entornos; la facturación sigue apagada (DEC-310).
describe('Bandera del taller (IT-389)', () => {
  it('AC-1123-1: entorno.ts y entorno.desarrollo.ts traen taller encendida y fis apagada', () => {
    for (const n of ['entorno.ts', 'entorno.desarrollo.ts']) {
      const t = leer(n);
      expect(t, n).toMatch(/^\s*taller:\s*true\b/m);
      expect(t, n).not.toMatch(/^\s*taller:\s*false\b/m);
      expect(t, n).toMatch(/^\s*fis:\s*false\b/m);
      expect(t, n).not.toMatch(/^\s*fis:\s*true\b/m);
    }
  });
  it('el código de TAL no usa caches ni el trabajador de servicio (nada del negocio se guarda en el equipo)', () => {
    const fuentes = archivosDe(['aplicacion/src/app/taller', 'bibliotecas/nucleo/taller'], ['.ts']);
    expect(fuentes.length).toBeGreaterThan(3);
    for (const f of fuentes)
      expect(f.texto, f.ruta).not.toMatch(
        /\bcaches\b|serviceWorker|ngsw|CacheStorage|localStorage|indexedDB/,
      );
  });
});
