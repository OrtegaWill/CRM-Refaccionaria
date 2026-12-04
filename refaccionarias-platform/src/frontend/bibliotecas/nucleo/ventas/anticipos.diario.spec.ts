import {
  anotarOperacionDeDinero,
  devolucionesDeAnticipoPendientes,
  diarioDeAplicaciones,
  dineroSinResolver,
} from './diario-de-dinero';

describe('IT-102 SPEC-VEN-003 §5.1: diarios de anticipos', () => {
  beforeEach(() => localStorage.clear());

  it('BR-POS-001: una devolución de anticipo sin confirmar cuenta como pendiente para el corte', () => {
    anotarOperacionDeDinero({
      usuarioId: 'u-prueba',
      tipo: 'devolucionAnticipo',
      clave: 'k1',
      operacionId: 'op-1',
      documentoId: 'ant-1',
      pagoIds: ['p-1'],
    });
    expect(devolucionesDeAnticipoPendientes('u-prueba').map((e) => e.operacionId)).toEqual([
      'op-1',
    ]);
    expect(devolucionesDeAnticipoPendientes('otra-persona')).toEqual([]);
  });

  it('una aplicación sin confirmar no se mezcla con las cancelaciones ni devoluciones del documento', () => {
    diarioDeAplicaciones.anotar({
      usuarioId: 'u-prueba',
      clave: 'k2',
      aplicacionId: 'apl-1',
      documentoId: 'doc-1',
      anticipoId: 'ant-1',
    });
    expect(dineroSinResolver('u-prueba', 'doc-1')).toEqual([]);
    expect(diarioDeAplicaciones.pendientesDe('u-prueba').length).toBe(1);
  });
});
