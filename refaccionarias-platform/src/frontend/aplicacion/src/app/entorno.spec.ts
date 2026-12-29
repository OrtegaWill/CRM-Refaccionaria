import { entorno as produccion } from './entorno';
import { entorno as desarrollo } from './entorno.desarrollo';

// IT-019, criterio 3: las banderas de IT-015 están encendidas en ambos entornos; la de SYN-001a, no.
describe('Banderas de los entornos (IT-019)', () => {
  for (const [nombre, entorno] of [
    ['producción', produccion],
    ['desarrollo', desarrollo],
  ] as const) {
    it(`${nombre}: contrasenaInicialGeneradaPorServidor y verificarParaDesbloquear encendidas, pcConParDeClaves apagada`, () => {
      expect(entorno.banderas?.contrasenaInicialGeneradaPorServidor).toBe(true);
      expect(entorno.banderas?.verificarParaDesbloquear).toBe(true);
      expect(entorno.banderas?.pcConParDeClaves).toBe(false);
    });
  }
});

describe('Bandera de anticipos (IT-101)', () => {
  // En `ng test`, `entorno.ts` se sustituye por el de desarrollo (L4): producción se verifica como
  // texto en `herramientas/banderas.prueba.mjs` (encendida desde IT-171, DEC-204).
  it('encendida en desarrollo', () => {
    expect(desarrollo.banderas?.anticipos).toBe(true);
  });
});

describe('Bandera del taller (IT-389)', () => {
  it('AC-1123-1: encendida en desarrollo (producción se verifica como texto en banderas.prueba.mjs)', () => {
    expect(desarrollo.banderas?.taller).toBe(true);
  });
});
