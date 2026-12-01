import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';

// IT-017, m1/B2: `ng test` compila con la configuración de desarrollo, que sustituye entorno.ts por
// entorno.desarrollo.ts; una prueba de componentes nunca vería el archivo de producción. Se lee como texto.
const leer = (nombre) =>
  readFileSync(fileURLToPath(new URL(`../aplicacion/src/app/${nombre}`, import.meta.url)), 'utf8');

describe('Bandera pcConParDeClaves apagada en los dos entornos (IT-017)', () => {
  for (const archivo of ['entorno.ts', 'entorno.desarrollo.ts']) {
    it(`${archivo} declara pcConParDeClaves: false`, () => {
      expect(leer(archivo)).toMatch(/^\s*pcConParDeClaves:\s*false\b/m);
      expect(leer(archivo)).not.toMatch(/^\s*pcConParDeClaves:\s*true\b/m);
    });
  }
});
