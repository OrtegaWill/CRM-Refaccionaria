import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';

// IT-017, m1/B2: `ng test` compila con la configuración de desarrollo, que sustituye entorno.ts por
// entorno.desarrollo.ts; una prueba de componentes nunca vería el archivo de producción. Se lee como texto.
const leer = (nombre) =>
  readFileSync(fileURLToPath(new URL(`../aplicacion/src/app/${nombre}`, import.meta.url)), 'utf8');

describe('Bandera pcConParDeClaves (IT-017, IT-024)', () => {
  it('entorno.ts (producción) la declara encendida: sin token de desarrollo, la PC entra con su par de claves', () => {
    expect(leer('entorno.ts')).toMatch(/^\s*pcConParDeClaves:\s*true\b/m);
    expect(leer('entorno.ts')).not.toMatch(/^\s*pcConParDeClaves:\s*false\b/m);
  });
  it('entorno.desarrollo.ts la deja apagada: el desarrollo usa el token de terminal', () => {
    expect(leer('entorno.desarrollo.ts')).toMatch(/^\s*pcConParDeClaves:\s*false\b/m);
  });
});
