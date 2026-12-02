import { anotarCobro, cobrosSinResolver, resolverCobro } from './diario-de-cobro';

const ENTRADA = {
  usuarioId: 'u-1',
  tipo: 'venta' as const,
  clave: 'clave-1',
  documentoId: 'doc-1',
  pagoIds: ['pg-1', 'pg-2'],
};

describe('Diario local de cobros (IT-033, criterio 3; SPEC-POS-001 §5.1)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  it('anota la clave, el documento y los pagos antes de enviar', () => {
    anotarCobro(ENTRADA);
    expect(cobrosSinResolver('u-1')).toEqual([ENTRADA]);
  });

  it('guarda solo identificadores: nada de importes, productos ni datos de tarjeta', () => {
    anotarCobro(ENTRADA);
    const crudo = localStorage.getItem('pos.diario-de-cobros') ?? '';
    expect(Object.keys(JSON.parse(crudo)[0]).sort()).toEqual([
      'clave',
      'documentoId',
      'pagoIds',
      'tipo',
      'usuarioId',
    ]);
  });

  it('otra persona no ve lo de quien lo anotó', () => {
    anotarCobro(ENTRADA);
    expect(cobrosSinResolver('u-2')).toEqual([]);
  });

  it('el mismo documento se actualiza, no se duplica; resolver lo borra', () => {
    anotarCobro(ENTRADA);
    anotarCobro({ ...ENTRADA, clave: 'clave-2' });
    expect(cobrosSinResolver('u-1').map((e) => e.clave)).toEqual(['clave-2']);
    resolverCobro('doc-1');
    expect(cobrosSinResolver('u-1')).toEqual([]);
    expect(localStorage.getItem('pos.diario-de-cobros')).toBeNull();
  });

  it('un diario dañado no rompe nada', () => {
    localStorage.setItem('pos.diario-de-cobros', '{no es json');
    expect(cobrosSinResolver('u-1')).toEqual([]);
    localStorage.setItem('pos.diario-de-cobros', JSON.stringify([{ x: 1 }, 'a']));
    expect(cobrosSinResolver('u-1')).toEqual([]);
  });
});
