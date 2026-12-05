import {
  ANTIGUEDAD_MAXIMA_MS,
  VIGENCIA_DEL_LATIDO_MS,
  anotarCobro,
  cobroVencido,
  cobrosDeOtraPestana,
  cobrosPendientesDe,
  cobrosSinResolver,
  diarioDisponible,
  duenoDeEstaPestana,
  marcarCobroVencido,
  quitarCobroVencido,
  renovarLatido,
  resolverCobro,
  tomarCobro,
} from './diario-de-cobro';

const ENTRADA = {
  usuarioId: 'u-1',
  tipo: 'venta' as const,
  clave: 'clave-1',
  documentoId: 'doc-1',
  pagoIds: ['pg-1', 'pg-2'],
};
const CLAVE = 'pos.diario-de-cobros';
const AHORA = 1_800_000_000_000;
const guardado = () => JSON.parse(localStorage.getItem(CLAVE) ?? '[]') as Record<string, unknown>[];
/** Una entrada como la dejaría OTRA pestaña. */
const deOtra = (extra: Record<string, unknown> = {}) =>
  localStorage.setItem(
    CLAVE,
    JSON.stringify([{ ...ENTRADA, dueno: 'otra-pestana', latido: AHORA, ...extra }]),
  );

describe('Diario local de cobros (IT-033, criterio 3; SPEC-POS-001 §5.1)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    localStorage.clear();
    vi.restoreAllMocks();
  });

  it('anota la clave, el documento y los pagos antes de enviar, a nombre de esta pestaña', () => {
    expect(anotarCobro(ENTRADA, AHORA)).toBe(true);
    expect(cobrosSinResolver('u-1', AHORA)).toEqual([
      { ...ENTRADA, dueno: duenoDeEstaPestana(), latido: AHORA },
    ]);
  });

  it('guarda solo identificadores: nada de importes, productos ni datos de tarjeta', () => {
    anotarCobro(ENTRADA, AHORA);
    expect(Object.keys(guardado()[0]).sort()).toEqual([
      'clave',
      'documentoId',
      'dueno',
      'latido',
      'pagoIds',
      'tipo',
      'usuarioId',
    ]);
  });

  it('otra persona no ve lo de quien lo anotó', () => {
    anotarCobro(ENTRADA, AHORA);
    expect(cobrosSinResolver('u-2', AHORA)).toEqual([]);
    expect(cobrosPendientesDe('u-2', AHORA)).toEqual([]);
  });

  it('el mismo documento se actualiza, no se duplica; resolver lo borra', () => {
    anotarCobro(ENTRADA, AHORA);
    anotarCobro({ ...ENTRADA, clave: 'clave-2' }, AHORA);
    expect(cobrosSinResolver('u-1', AHORA).map((e) => e.clave)).toEqual(['clave-2']);
    resolverCobro('doc-1', AHORA);
    expect(cobrosSinResolver('u-1', AHORA)).toEqual([]);
    expect(localStorage.getItem(CLAVE)).toBeNull();
  });

  describe('valida los tipos: un diario dañado o manipulado no se interpreta', () => {
    it('no es JSON o no es una lista', () => {
      localStorage.setItem(CLAVE, '{no es json');
      expect(cobrosSinResolver('u-1', AHORA)).toEqual([]);
      localStorage.setItem(CLAVE, JSON.stringify({ usuarioId: 'u-1' }));
      expect(cobrosSinResolver('u-1', AHORA)).toEqual([]);
    });

    it.each([
      ['usuarioId que no es texto', { usuarioId: 7 }],
      ['tipo desconocido', { tipo: 'otra-cosa' }],
      ['clave de más de 64 caracteres', { clave: 'k'.repeat(65) }],
      ['clave vacía', { clave: '' }],
      ['documentoId que no es texto', { documentoId: null }],
      ['pagoIds que no es lista', { pagoIds: 'pg-1' }],
      ['pagoIds con algo que no es texto', { pagoIds: ['pg-1', 3] }],
      ['dueño ausente', { dueno: undefined }],
      ['latido que no es número', { latido: 'ayer' }],
      ['latido infinito', { latido: null }],
    ])('descarta una entrada con %s', (_n, malo) => {
      localStorage.setItem(
        CLAVE,
        JSON.stringify([
          { ...ENTRADA, dueno: duenoDeEstaPestana(), latido: AHORA, ...malo },
          { ...ENTRADA, documentoId: 'doc-bueno', dueno: duenoDeEstaPestana(), latido: AHORA },
        ]),
      );
      expect(cobrosSinResolver('u-1', AHORA).map((e) => e.documentoId)).toEqual(['doc-bueno']);
    });
  });

  it('limpia por antigüedad las entradas viejas de cualquier persona al escribir', () => {
    localStorage.setItem(
      CLAVE,
      JSON.stringify([
        {
          ...ENTRADA,
          usuarioId: 'otra-persona',
          documentoId: 'doc-viejo',
          dueno: 'x',
          latido: AHORA - ANTIGUEDAD_MAXIMA_MS - 1,
        },
        {
          ...ENTRADA,
          usuarioId: 'otra-persona',
          documentoId: 'doc-reciente',
          dueno: 'x',
          latido: AHORA - 1000,
        },
      ]),
    );
    anotarCobro({ ...ENTRADA, documentoId: 'doc-nuevo' }, AHORA);
    expect(
      guardado()
        .map((e) => e['documentoId'])
        .sort(),
    ).toEqual(['doc-nuevo', 'doc-reciente']);
  });

  describe('sin poder escribir se sabe ANTES de cobrar', () => {
    it('diarioDisponible dice que sí con almacenamiento y no si escribir falla', () => {
      expect(diarioDisponible()).toBe(true);
      vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
        throw new DOMException('lleno', 'QuotaExceededError');
      });
      expect(diarioDisponible()).toBe(false);
      expect(anotarCobro(ENTRADA, AHORA)).toBe(false);
    });
  });

  describe('dos pestañas: un cobro en curso de otra no se toca', () => {
    it('una entrada de otra pestaña con latido reciente no se recupera, no se toma y no se borra', () => {
      deOtra();
      expect(cobrosSinResolver('u-1', AHORA)).toEqual([]);
      expect(cobrosDeOtraPestana('u-1', AHORA)).toHaveLength(1);
      expect(tomarCobro('doc-1', AHORA)).toBe(false);
      resolverCobro('doc-1', AHORA);
      expect(guardado()).toHaveLength(1);
      expect(guardado()[0]['dueno']).toBe('otra-pestana');
    });

    it('esta pestaña no pisa con su propio envío el documento que otra tiene en curso', () => {
      deOtra();
      expect(anotarCobro({ ...ENTRADA, clave: 'otra-clave' }, AHORA)).toBe(false);
      expect(guardado()[0]['clave']).toBe('clave-1');
    });

    it('con todo y eso, el corte la ve: es un cobro sin resolver del usuario', () => {
      deOtra();
      expect(cobrosPendientesDe('u-1', AHORA)).toHaveLength(1);
    });

    it('si la otra pestaña muere (latido vencido) esta recupera, toma y puede resolver', () => {
      deOtra({ latido: AHORA - VIGENCIA_DEL_LATIDO_MS - 1 });
      expect(cobrosSinResolver('u-1', AHORA)).toHaveLength(1);
      expect(tomarCobro('doc-1', AHORA)).toBe(true);
      expect(guardado()[0]['dueno']).toBe(duenoDeEstaPestana());
      resolverCobro('doc-1', AHORA);
      expect(localStorage.getItem(CLAVE)).toBeNull();
    });

    it('una pestaña viva en segundo plano, con el temporizador limitado a uno por minuto, no se da por muerta', () => {
      // Su último latido es de hace 65 s (se saltó un par): sigue siendo de una pestaña viva y no se le toca nada.
      deOtra({ latido: AHORA - 65_000 });
      expect(cobrosSinResolver('u-1', AHORA)).toEqual([]);
      expect(cobrosDeOtraPestana('u-1', AHORA)).toHaveLength(1);
      expect(tomarCobro('doc-1', AHORA)).toBe(false);
      resolverCobro('doc-1', AHORA);
      expect(guardado()).toHaveLength(1);
      expect(VIGENCIA_DEL_LATIDO_MS).toBeGreaterThanOrEqual(3 * 60_000);
    });

    it('el latido de esta pestaña mantiene viva su entrada; el de otra no se toca', () => {
      anotarCobro(ENTRADA, AHORA);
      renovarLatido('doc-1', AHORA + 5000);
      expect(guardado()[0]['latido']).toBe(AHORA + 5000);
      localStorage.clear();
      deOtra();
      renovarLatido('doc-1', AHORA + 5000);
      expect(guardado()[0]['latido']).toBe(AHORA);
    });
  });
});

describe('Diario de cobros: marca de vencido (IT-244, decisión tras el segundo fallo)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  it('se guarda en la entrada, repetir el envío no la quita y solo `quitarCobroVencido` la borra', () => {
    anotarCobro(ENTRADA, AHORA);
    expect(cobroVencido('doc-1', AHORA)).toBe(false);
    marcarCobroVencido('doc-1', AHORA + 1);
    expect(guardado()[0]['vencidoEn']).toBe(AHORA + 1);
    expect(cobroVencido('doc-1', AHORA)).toBe(true);
    // La repetición vuelve a anotar (misma clave): la marca sigue.
    anotarCobro(ENTRADA, AHORA + 2);
    expect(guardado()[0]['vencidoEn']).toBe(AHORA + 1);
    quitarCobroVencido('doc-1', AHORA + 3);
    expect(cobroVencido('doc-1', AHORA + 3)).toBe(false);
    expect('vencidoEn' in guardado()[0]).toBe(false);
  });

  it('una entrada antigua sin la marca sigue siendo válida y no cuenta como vencida', () => {
    deOtra();
    expect(cobrosPendientesDe('u-1', AHORA)).toHaveLength(1);
    expect(cobroVencido('doc-1', AHORA)).toBe(false);
  });

  it('una marca dañada no se interpreta: la entrada se ignora como cualquier otra inválida', () => {
    deOtra({ vencidoEn: 'ayer' });
    expect(cobrosPendientesDe('u-1', AHORA)).toEqual([]);
  });
});
