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
  it('apagada en producción y encendida en desarrollo', () => {
    expect(produccion.banderas?.anticipos).toBe(false);
    expect(desarrollo.banderas?.anticipos).toBe(true);
  });
});
