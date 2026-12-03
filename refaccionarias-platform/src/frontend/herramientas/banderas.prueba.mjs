import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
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
    // IT-061: CRM apagada hasta que su servidor esté integrado.
    expect(t).toMatch(/^\s*crm:\s*false\b/m);
    expect(t).not.toMatch(/^\s*crm:\s*true\b/m);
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
    // IT-061: CRM apagada hasta que su servidor esté integrado.
    expect(t).toMatch(/^\s*crm:\s*false\b/m);
    expect(t).not.toMatch(/^\s*crm:\s*true\b/m);
  });
});
