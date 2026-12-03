import { puedeAutorizar } from './permisos';

describe('puedeAutorizar (IT-049, recorrido; SPEC-CORE-002 §5.1)', () => {
  const con = (...p: string[]) => p.map((permiso) => ({ permiso }));
  it('`.autorizar` y `.autorizar_<algo>` abren la bandeja', () => {
    expect(puedeAutorizar(con('ven.descuento.autorizar'))).toBe(true);
    expect(puedeAutorizar(con('pos.corte.autorizar_diferencia'))).toBe(true);
    expect(puedeAutorizar(con('fin.credito.autorizar_excedente'))).toBe(true);
  });
  it('un permiso que no autoriza no la abre', () => {
    expect(puedeAutorizar(con('pos.corte.realizar', 'ven.venta.crear'))).toBe(false);
  });
});
