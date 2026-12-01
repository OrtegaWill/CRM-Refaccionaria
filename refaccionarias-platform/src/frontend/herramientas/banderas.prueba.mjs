import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { rutaDe } from './rutas.mjs';

// IT-019: `ng test` compila con la configuración de desarrollo, que sustituye entorno.ts por
// entorno.desarrollo.ts; por eso el archivo de producción se vigila leyendo su texto.
const leer = (n) => readFileSync(rutaDe(`../aplicacion/src/app/${n}`, import.meta.url), 'utf8');

describe('Banderas de los entornos (IT-019, criterio 3)', () => {
  for (const archivo of ['entorno.ts', 'entorno.desarrollo.ts']) {
    it(`${archivo}: las de IT-015 encendidas y pcConParDeClaves apagada`, () => {
      const t = leer(archivo);
      expect(t).toMatch(/contrasenaInicialGeneradaPorServidor:\s*true/);
      expect(t).toMatch(/verificarParaDesbloquear:\s*true/);
      expect(t).toMatch(/pcConParDeClaves:\s*false/);
    });
  }
});
