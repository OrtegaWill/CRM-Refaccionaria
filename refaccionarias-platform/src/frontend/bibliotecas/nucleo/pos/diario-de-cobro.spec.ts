import {
  ANTIGUEDAD_MAXIMA_MS,
  VIGENCIA_DEL_LATIDO_MS,
  anotarCobro,
  cobrosDeOtraPestana,
  cobrosPendientesDe,
  cobrosSinResolver,
  diarioDisponible,
  duenoDeEstaPestana,
  reclamarCobro,
  renovarLatido,
  resolverCobro,
  tomarCobro,
  usarPestana,
} from './diario-de-cobro';
import { type CandadosLike, type Pestana, crearPestana } from '../comun/pestana';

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

/** Web Locks de un navegador: lo que sostiene una pestaña se suelta al cerrarla. */
function navegador() {
  const tomados = new Map<string, object>();
  const ventana = () => {
    const candados: CandadosLike = {
      async request(nombre, _o, cuando) {
        await Promise.resolve();
        if (tomados.has(nombre)) return cuando(null);
        tomados.set(nombre, candados);
        try {
          return await cuando({ name: nombre });
        } finally {
          tomados.delete(nombre);
        }
      },
      query: async () => ({ held: [...tomados.keys()].map((name) => ({ name })) }),
    };
    return {
      candados,
      cerrar: () => tomados.forEach((v, k) => v === candados && tomados.delete(k)),
    };
  };
  return { ventana };
}

describe('Reclamar el cobro de otra pestaña (IT-329, H2; AC: nunca dos pestañas en el mismo cobro)', () => {
  let anterior: Pestana | null = null;
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    if (anterior) usarPestana(anterior);
    anterior = null;
    Reflect.deleteProperty(navigator, 'locks');
    localStorage.clear();
  });

  function abrir(candados: CandadosLike | null, id: string): Pestana {
    const sesion = new Map<string, string>();
    return crearPestana({
      sesion: {
        getItem: (k) => sesion.get(k) ?? null,
        setItem: (k, v) => void sesion.set(k, v),
        removeItem: (k) => void sesion.delete(k),
      },
      compartido: null,
      candados,
      ahora: () => AHORA,
      nuevoId: () => id,
      alDescargar: () => undefined,
    });
  }
  /** Desde aquí «esta pestaña» es `p`, con sus candados. */
  function estarEn(p: Pestana, candados: CandadosLike | null): void {
    const previa = usarPestana(p);
    anterior ??= previa;
    Object.defineProperty(navigator, 'locks', { configurable: true, value: candados ?? undefined });
  }
  /** A anota su cobro; B queda como «esta pestaña». */
  async function dosPestanas() {
    const n = navegador();
    const a = n.ventana();
    const b = n.ventana();
    const pa = abrir(a.candados, 'pestana-a');
    const pb = abrir(b.candados, 'pestana-b');
    await pa.lista;
    await pb.lista;
    estarEn(pa, a.candados);
    anotarCobro(ENTRADA, AHORA);
    estarEn(pb, b.candados);
    return { n, a, b, pa };
  }

  it('IT-329: con las dos pestañas vivas no se reclama, ni con el latido fresco ni vencido', async () => {
    await dosPestanas();
    for (const t of [AHORA + 1, AHORA + VIGENCIA_DEL_LATIDO_MS + 1]) {
      expect(await reclamarCobro('u-1', 'doc-1', true, t)).toBeNull();
    }
    expect(guardado()[0]['dueno']).toBe('pestana-a');
  });

  it('IT-329: cerrada la pestaña dueña, se reclama de inmediato', async () => {
    const { a } = await dosPestanas();
    a.cerrar();
    expect((await reclamarCobro('u-1', 'doc-1', true, AHORA + 1))?.clave).toBe('clave-1');
    expect(guardado()[0]['dueno']).toBe('pestana-b');
  });

  it('IT-329: sin forma de sondear, la pestaña cerrada espera a que venza el latido', async () => {
    const { a } = await dosPestanas();
    a.cerrar();
    expect(await reclamarCobro('u-1', 'doc-1', false, AHORA + 1)).toBeNull();
    expect(
      await reclamarCobro('u-1', 'doc-1', false, AHORA + VIGENCIA_DEL_LATIDO_MS),
    ).not.toBeNull();
  });

  it('IT-329: sin Web Locks se conserva la espera de la vigencia del latido', async () => {
    const pa = abrir(null, 'pestana-a');
    const pb = abrir(null, 'pestana-b');
    estarEn(pa, null);
    anotarCobro(ENTRADA, AHORA);
    estarEn(pb, null);
    expect(
      await reclamarCobro('u-1', 'doc-1', true, AHORA + VIGENCIA_DEL_LATIDO_MS - 1),
    ).toBeNull();
    expect(guardado()[0]['dueno']).toBe('pestana-a');
    expect(
      await reclamarCobro('u-1', 'doc-1', true, AHORA + VIGENCIA_DEL_LATIDO_MS),
    ).not.toBeNull();
  });

  it('IT-329: una tercera pestaña que aún no ve la toma en el diario no la reclama también', async () => {
    const { n, a } = await dosPestanas();
    a.cerrar();
    const deA = localStorage.getItem(CLAVE) as string;
    expect(await reclamarCobro('u-1', 'doc-1', true, AHORA + 1)).not.toBeNull();
    const c = n.ventana();
    const pc = abrir(c.candados, 'pestana-c');
    await pc.lista;
    estarEn(pc, c.candados);
    localStorage.setItem(CLAVE, deA); // C lee el diario de antes de la toma de B
    expect(await reclamarCobro('u-1', 'doc-1', true, AHORA + 2)).toBeNull();
    expect(guardado()[0]['dueno']).toBe('pestana-a');
  });

  it('IT-329: si la dueña volvió (recarga) después de preguntar si vivía, no se le quita', async () => {
    const { b } = await dosPestanas();
    // La consulta de candados contestó «muerta», pero el candado del dueño ya está tomado otra vez.
    estarEn(
      { dueno: () => 'pestana-b', lista: Promise.resolve(), vivaDe: async () => false },
      b.candados,
    );
    expect(await reclamarCobro('u-1', 'doc-1', true, AHORA + 1)).toBeNull();
    expect(guardado()[0]['dueno']).toBe('pestana-a');
  });

  it('IT-329: si los candados no pueden contestar, se conserva la espera', async () => {
    const { a, b } = await dosPestanas();
    a.cerrar();
    estarEn(
      { dueno: () => 'pestana-b', lista: Promise.resolve(), vivaDe: async () => null },
      b.candados,
    );
    expect(await reclamarCobro('u-1', 'doc-1', true, AHORA + 1)).toBeNull();
    expect(guardado()[0]['dueno']).toBe('pestana-a');
  });

  it('IT-329: el cobro de otra persona no se reclama', async () => {
    const { a } = await dosPestanas();
    a.cerrar();
    expect(await reclamarCobro('u-2', 'doc-1', true, AHORA + 1)).toBeNull();
  });
});
