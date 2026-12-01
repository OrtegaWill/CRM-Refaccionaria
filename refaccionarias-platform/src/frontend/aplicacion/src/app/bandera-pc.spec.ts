import { entorno as produccion } from './entorno';
import { entorno as desarrollo } from './entorno.desarrollo';

// IT-017, m1: la PC con par de claves queda apagada en ambos entornos hasta que SYN-001a esté integrado.
describe('Bandera pcConParDeClaves (IT-017)', () => {
  it('apagada en producción y en desarrollo', () => {
    expect(produccion.banderas?.pcConParDeClaves).toBe(false);
    expect(desarrollo.banderas?.pcConParDeClaves).toBe(false);
  });
});
