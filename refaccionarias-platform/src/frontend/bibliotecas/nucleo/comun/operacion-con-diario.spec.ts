import { usarPestana } from '@nucleo/comun/diario-de-envios';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { OperacionConDiario } from './operacion-con-diario';
import type { CandadosLike } from './pestana';
import type { AdaptadorDeDiario } from './operacion-con-diario';
import type { ResultadoApi } from './llamar-api';

interface D {
  readonly id: string;
  readonly grupo: string;
  readonly clase: 'recepcion' | 'devolucion';
}

/** IT-049 punto 5: una operación «desconocida» tras recargar solo se consulta, y se libera al saber qué pasó. */
function armar(respuestas: ('red' | 'si' | 'no')[]) {
  const entrada: D = { id: 'op-1', grupo: 'c-1', clase: 'devolucion' };
  const resueltas: string[] = [];
  const adaptador: AdaptadorDeDiario<D> = {
    usuarioId: () => 'ana',
    consulta: async (): Promise<ResultadoApi<unknown>> => {
      const r = respuestas.shift();
      if (r === 'si') return { ok: true, valor: {} };
      if (r === 'no')
        return { ok: false, error: { clase: 'no-existe', mensaje: '', recargar: false } };
      return { ok: false, error: { clase: 'sin-red', mensaje: '', recargar: false } };
    },
    idDe: (d) => d.id,
    grupoDe: (d) => d.grupo,
    claseDe: (d) => d.clase,
    anotar: () => undefined,
    renovarLatido: () => undefined,
    sinResolver: () => [{ id: entrada.id, dueno: 'esta', datos: entrada }],
    deOtraPestana: () => [],
    tomar: () => true,
    resolver: (id) => void resueltas.push(id),
    intervaloDelLatidoMs: 1000,
  };
  return { op: new OperacionConDiario<D, never>(adaptador), resueltas };
}

/** IT-109: una pestaña cuya primera marca no se pudo escribir. */
function pestanaRota() {
  const lista = Promise.reject(new Error('QuotaExceededError'));
  lista.catch(() => undefined);
  return usarPestana({ dueno: () => 'rota', lista, vivaDe: async () => null });
}

describe('OperacionConDiario: recuperadas «desconocido» (IT-049, punto 5)', () => {
  it('sin red no se envía otra de la misma clase y grupo, pero sí una de otra clase', async () => {
    const { op, resueltas } = armar(['red']);
    await op.recuperar('c-1');
    expect(op.hayDesconocidas).toBe(true);
    expect(resueltas).toEqual([]);
    expect(op.bloqueaA({ id: 'op-2', grupo: 'c-1', clase: 'devolucion' })).toBe(true);
    expect(op.bloqueaA({ id: 'op-3', grupo: 'c-1', clase: 'recepcion' })).toBe(false);
    expect(op.bloqueaA({ id: 'op-4', grupo: 'c-2', clase: 'devolucion' })).toBe(false);
    const llamada = vi.fn();
    expect(await op.enviar({ id: 'op-2', grupo: 'c-1', clase: 'devolucion' }, llamada)).toBeNull();
    expect(llamada).not.toHaveBeenCalled();
  });

  it('al consultar de nuevo: sigue sin red => sigue bloqueada; 404 => se libera y la entrada se resuelve', async () => {
    const { op, resueltas } = armar(['red', 'red', 'no']);
    await op.recuperar('c-1');
    expect(await op.consultarRecuperadas()).toBe(1);
    expect(op.hayDesconocidas).toBe(true);
    expect(await op.consultarRecuperadas()).toBe(0);
    expect(op.recuperadas()[0].existe).toBe('no');
    expect(resueltas).toEqual(['op-1']);
    expect(op.bloqueaA({ id: 'op-2', grupo: 'c-1', clase: 'devolucion' })).toBe(false);
  });

  it('200 => quedó registrada: se resuelve y no se repite', async () => {
    const { op, resueltas } = armar(['red', 'si']);
    await op.recuperar('c-1');
    await op.consultarRecuperadas();
    expect(op.recuperadas()[0].existe).toBe('si');
    expect(resueltas).toEqual(['op-1']);
  });
});

describe('OperacionConDiario sin marca de pestaña (IT-109)', () => {
  it('no envía, lo dice y queda libre', async () => {
    const anterior = pestanaRota();
    try {
      const { op } = armar([]);
      const llamada = vi.fn();
      const r = await op.enviar({ id: 'op-2', grupo: 'c-1', clase: 'recepcion' }, llamada);
      expect(llamada).not.toHaveBeenCalled();
      expect(r?.destino).toBe('no-aplicado');
      expect(JSON.stringify(r?.resultado)).toContain('Libera espacio');
      expect(op.fase()).toBe('libre');
    } finally {
      usarPestana(anterior);
    }
  });

  it('«comprobar de nuevo» no consulta ni resuelve: un 404 no borra el registro de otra pestaña viva', async () => {
    const anterior = pestanaRota();
    try {
      const { op, resueltas } = armar(['no']);
      await op.recuperar('c-1');
      expect(await op.consultarRecuperadas()).toBe(1);
      expect(op.recuperadas().map((x) => x.existe)).toEqual(['desconocido']);
      expect(resueltas).toEqual([]);
    } finally {
      usarPestana(anterior);
    }
  });

  it('consultar un envío por confirmar tampoco consulta ni resuelve', async () => {
    const { op, resueltas } = armar(['no']);
    const sinRed = { ok: false, error: { clase: 'sin-red' } } as never;
    await op.enviar({ id: 'op-2', grupo: 'c-1', clase: 'recepcion' }, async () => sinRed);
    const anterior = pestanaRota();
    try {
      expect(await op.consultar()).toBe('desconocido');
      // IT-110: la pantalla sabe que debe explicar la falta de espacio.
      expect(op.sinPestana()).toBe(true);
      expect(op.fase()).toBe('por-confirmar');
      expect(resueltas).toEqual([]);
    } finally {
      op.descartar();
      usarPestana(anterior);
    }
  });

  it('al recuperar no consulta ni resuelve: lo pendiente queda a la vista como desconocido', async () => {
    const anterior = pestanaRota();
    try {
      const { op, resueltas } = armar([]);
      expect((await op.recuperar('c-1')).map((x) => x.existe)).toEqual(['desconocido']);
      expect(resueltas).toEqual([]);
      await expect(op.consultar()).resolves.toBe('desconocido');
    } finally {
      usarPestana(anterior);
    }
  });
});

describe('Sin usuario en sesión (DEC-196)', () => {
  const entrada: D = { id: 'op-9', grupo: 'c-9', clase: 'devolucion' };
  const sinSesion = (exige: boolean) =>
    new OperacionConDiario<D, { ok: true }>({
      usuarioId: () => null,
      consulta: async () => ({ ok: true as const, valor: null }),
      idDe: (d) => d.id,
      grupoDe: (d) => d.grupo,
      anotar: () => true,
      exigeDiario: () => exige,
      renovarLatido: () => undefined,
      sinResolver: () => [],
      deOtraPestana: () => [],
      tomar: () => true,
      resolver: () => undefined,
      intervaloDelLatidoMs: 1000,
    });

  it('lo que exige diario no sale', async () => {
    const llamada = vi.fn(async () => ({ ok: true as const }));
    const r = await sinSesion(true).enviar(entrada, llamada);
    expect(llamada).not.toHaveBeenCalled();
    expect(r?.destino).toBe('no-aplicado');
  });

  it('lo que no lo exige sale como siempre', async () => {
    const llamada = vi.fn(async () => ({ ok: true as const }));
    await sinSesion(false).enviar(entrada, llamada);
    expect(llamada).toHaveBeenCalledTimes(1);
  });
});

/** Una respuesta que la prueba entrega cuando quiere; `pedida` avisa de que ya se pidió. */
function diferida<T>() {
  let responder!: (r: T) => void;
  let avisar!: () => void;
  const respuesta = new Promise<T>((r) => (responder = r));
  const pedida = new Promise<void>((r) => (avisar = r));
  return { responder, pedida, pedir: () => (avisar(), respuesta) };
}

type Respuesta = ResultadoApi<unknown>;
const exito: Respuesta = { ok: true, valor: {} };
const fallo = (clase: 'sin-red' | 'regla' | 'no-existe'): Respuesta => ({
  ok: false,
  error: { clase, mensaje: '', recargar: false },
});
const TARDIAS: readonly (readonly [string, Respuesta])[] = [
  ['sin red', fallo('sin-red')],
  ['un 2xx', exito],
  ['un 422', fallo('regla')],
];

/** IT-182: un diario en memoria, para ver qué queda anotado. */
function conDiario(consulta: () => Promise<Respuesta> = async () => fallo('no-existe')) {
  const anotadas = new Map<string, D>();
  const consultas: string[] = [];
  const latidos: string[] = [];
  const adaptador: AdaptadorDeDiario<D> = {
    usuarioId: () => 'ana',
    consulta: (d) => (consultas.push(d.id), consulta()),
    idDe: (d) => d.id,
    grupoDe: (d) => d.grupo,
    claseDe: (d) => d.clase,
    anotar: (_, d) => void anotadas.set(d.id, d),
    renovarLatido: (id) => void latidos.push(id),
    sinResolver: (_, g) =>
      [...anotadas.values()]
        .filter((d) => d.grupo === g)
        .map((d) => ({ id: d.id, dueno: 'esta', datos: d })),
    deOtraPestana: () => [],
    tomar: () => true,
    resolver: (id) => void anotadas.delete(id),
    intervaloDelLatidoMs: 1000,
  };
  const nueva = () => new OperacionConDiario<D, Respuesta>(adaptador);
  return { op: nueva(), nueva, anotadas, consultas, latidos };
}

const envio = (id: string): D => ({ id, grupo: 'c-9', clase: 'devolucion' });

describe('OperacionConDiario: respuesta tardía de un envío descartado (IT-182, L27)', () => {
  for (const [nombre, tardia] of TARDIAS) {
    it(`envío: ${nombre} no revive la operación ni borra la entrada`, async () => {
      const { op, anotadas, consultas } = conDiario();
      const r = diferida<Respuesta>();
      const llamada = vi.fn(r.pedir);
      const enviado = op.enviar(envio('t-1'), llamada);
      await r.pedida;
      op.descartar();
      r.responder(tardia);
      expect(await enviado).toBeNull();
      expect(op.fase()).toBe('libre');
      expect(op.hayEnvio).toBe(false);
      expect(await op.reintentar()).toBeNull();
      expect(llamada).toHaveBeenCalledTimes(1);
      expect(consultas).toEqual([]);
      expect([...anotadas.keys()]).toEqual(['t-1']);
    });

    it(`reintento: ${nombre} no revive la operación ni borra la entrada`, async () => {
      const { op, anotadas } = conDiario();
      const r = diferida<Respuesta>();
      let primera = true;
      const llamada = vi.fn(() => {
        if (!primera) return r.pedir();
        primera = false;
        return Promise.resolve(fallo('sin-red'));
      });
      await op.enviar(envio('t-2'), llamada);
      const repetido = op.reintentar();
      await r.pedida;
      op.descartar();
      r.responder(tardia);
      expect(await repetido).toBeNull();
      expect(op.fase()).toBe('libre');
      expect(op.hayEnvio).toBe(false);
      expect(llamada).toHaveBeenCalledTimes(2);
      expect([...anotadas.keys()]).toEqual(['t-2']);
    });
  }

  it('la respuesta tardía no toca el envío nuevo', async () => {
    const { op, anotadas } = conDiario();
    const vieja = diferida<Respuesta>();
    const nueva = diferida<Respuesta>();
    const primero = op.enviar(envio('t-3'), vieja.pedir);
    await vieja.pedida;
    op.descartar();
    const segundo = op.enviar(envio('t-4'), nueva.pedir);
    await nueva.pedida;
    vieja.responder(exito);
    expect(await primero).toBeNull();
    expect(op.fase()).toBe('enviando');
    nueva.responder(fallo('sin-red'));
    expect((await segundo)?.datos.id).toBe('t-4');
    expect(op.fase()).toBe('por-confirmar');
    expect([...anotadas.keys()]).toEqual(['t-3', 't-4']);
  });

  it('descartado antes de salir: no se envía ni se anota', async () => {
    const { op, anotadas } = conDiario();
    const llamada = vi.fn(async () => exito);
    const enviado = op.enviar(envio('t-5'), llamada);
    op.descartar();
    expect(await enviado).toBeNull();
    expect(llamada).not.toHaveBeenCalled();
    expect(anotadas.size).toBe(0);
    expect(op.fase()).toBe('libre');
  });

  for (const [nombre, tardia] of [
    ['200', exito],
    ['404', fallo('no-existe')],
    ['sin red', fallo('sin-red')],
  ] as const) {
    it(`consulta: un ${nombre} tardío no cambia la fase ni borra la entrada`, async () => {
      const r = diferida<Respuesta>();
      const { op, anotadas } = conDiario(r.pedir);
      await op.enviar(envio('t-6'), async () => fallo('sin-red'));
      const consultada = op.consultar();
      await r.pedida;
      op.descartar();
      r.responder(tardia);
      expect(await consultada).toBe('desconocido');
      expect(op.fase()).toBe('libre');
      expect([...anotadas.keys()]).toEqual(['t-6']);
    });
  }

  it('recuperación en curso: no deja nada a la vista ni resuelve, y no sigue consultando', async () => {
    const r = diferida<Respuesta>();
    const { op, anotadas, consultas } = conDiario(r.pedir);
    anotadas.set('t-7', envio('t-7'));
    anotadas.set('t-8', envio('t-8'));
    const recuperando = op.recuperar('c-9');
    await r.pedida;
    op.descartar();
    r.responder(fallo('no-existe'));
    expect(await recuperando).toEqual([]);
    expect(op.recuperadas()).toEqual([]);
    expect(consultas).toEqual(['t-7']);
    expect(anotadas.size).toBe(2);
  });

  it('consultar de nuevo las recuperadas: la respuesta tardía no las devuelve ni resuelve', async () => {
    const r = diferida<Respuesta>();
    let primera = true;
    const { op, anotadas } = conDiario(() => {
      if (!primera) return r.pedir();
      primera = false;
      return Promise.resolve(fallo('sin-red'));
    });
    anotadas.set('t-9', envio('t-9'));
    await op.recuperar('c-9');
    const consultadas = op.consultarRecuperadas();
    await r.pedida;
    op.descartar();
    expect(op.recuperadas()).toEqual([]);
    r.responder(exito);
    await consultadas;
    expect(op.recuperadas()).toEqual([]);
    expect(anotadas.size).toBe(1);
  });

  it('mientras el envío descartado sigue en el aire, un 404 no borra su entrada', async () => {
    const r = diferida<Respuesta>();
    const { op, nueva, anotadas } = conDiario();
    const enviado = op.enviar(envio('t-10'), r.pedir);
    await r.pedida;
    op.descartar();
    // La pantalla se abre otra vez antes de que llegue la respuesta.
    const otra = nueva();
    expect((await otra.recuperar('c-9')).map((x) => x.existe)).toEqual(['desconocido']);
    expect(anotadas.size).toBe(1);
    expect(otra.bloqueaA(envio('t-11'))).toBe(true);
    r.responder(fallo('sin-red'));
    await enviado;
    // Ya sin nada en el aire, el 404 sí es una confirmación.
    expect(await otra.consultarRecuperadas()).toBe(0);
    expect(anotadas.size).toBe(0);
  });
});

describe('OperacionConDiario: el latido de un envío en el aire (IT-182, revisión 2)', () => {
  afterEach(() => vi.useRealTimers());

  for (const caso of ['envío', 'reintento'] as const) {
    it(`${caso} descartado: sigue latiendo pasados 180 s y para cuando llega la respuesta`, async () => {
      vi.useFakeTimers();
      const { op, latidos } = conDiario();
      const r = diferida<Respuesta>();
      let primera = caso === 'reintento';
      const llamada = () => {
        if (!primera) return r.pedir();
        primera = false;
        return Promise.resolve(fallo('sin-red'));
      };
      let enviado = op.enviar(envio('l-1'), llamada);
      if (caso === 'reintento') {
        await enviado;
        enviado = op.reintentar();
      }
      await r.pedida;
      op.descartar();
      await vi.advanceTimersByTimeAsync(180_000);
      const antes = latidos.length;
      await vi.advanceTimersByTimeAsync(5_000);
      expect(latidos.length).toBeGreaterThan(antes);
      expect(latidos.at(-1)).toBe('l-1');
      r.responder(exito);
      await enviado;
      const alResponder = latidos.length;
      await vi.advanceTimersByTimeAsync(60_000);
      expect(latidos.length).toBe(alResponder);
      expect(vi.getTimerCount()).toBe(0);
    });
  }
});

/** H8 (IT-267, DEC-214): el diario con sonda. Respuestas de la consulta y de la sonda en colas separadas. */
type Resp = 'red' | 'si' | 'no' | 'mal-formada' | 'cuerpo-distinto' | 'servidor';
function respuesta(r: Resp | undefined): ResultadoApi<unknown> {
  if (r === 'si') return { ok: true, valor: {} };
  if (r === 'no') return { ok: false, error: { clase: 'no-existe', mensaje: '', recargar: false } };
  if (r === 'mal-formada')
    return {
      ok: false,
      error: { clase: 'regla', codigo: 'core.peticion_mal_formada', mensaje: '', recargar: false },
    } as never;
  if (r === 'cuerpo-distinto')
    return {
      ok: false,
      error: {
        clase: 'regla',
        codigo: 'core.idempotencia.cuerpo_distinto',
        mensaje: '',
        recargar: false,
      },
    } as never;
  if (r === 'servidor')
    return { ok: false, error: { clase: 'servidor', mensaje: '', recargar: false } } as never;
  return { ok: false, error: { clase: 'sin-red', mensaje: '', recargar: false } };
}

function armarConSonda(consultas: Resp[], sondas: Resp[], clave: string | null = 'k-entrada-41') {
  const entrada: D = { id: 'op-1', grupo: 'c-1', clase: 'devolucion' };
  const resueltas: string[] = [];
  const sondadas: string[] = [];
  const adaptador: AdaptadorDeDiario<D> = {
    usuarioId: () => 'ana',
    consulta: async () => respuesta(consultas.shift()),
    sonda: async (_d, k) => {
      sondadas.push(k);
      return respuesta(sondas.shift());
    },
    idDe: (d) => d.id,
    grupoDe: (d) => d.grupo,
    claseDe: (d) => d.clase,
    anotar: () => undefined,
    renovarLatido: () => undefined,
    sinResolver: () => [
      {
        id: entrada.id,
        dueno: 'esta',
        datos: entrada,
        ...(clave ? { clave, latido: Date.now() } : {}),
      },
    ],
    deOtraPestana: () => [],
    tomar: () => true,
    resolver: (id) => void resueltas.push(id),
    intervaloDelLatidoMs: 1000,
  };
  return { op: new OperacionConDiario<D, never>(adaptador), resueltas, sondadas };
}

describe('OperacionConDiario con sonda (H8, IT-267)', () => {
  it('R1: recuperada con clave, el 404 solo no la resuelve; la sonda con la clave de la entrada y su 400 sí', async () => {
    const { op, resueltas, sondadas } = armarConSonda(['no'], ['mal-formada']);
    const r = await op.recuperar('c-1');
    expect(sondadas).toEqual(['k-entrada-41']);
    expect(r.map((x) => x.existe)).toEqual(['no']);
    expect(resueltas).toEqual(['op-1']);
  });

  it('recuperada sin clave: el 404 queda desconocido, no se sondea ni se resuelve', async () => {
    const { op, resueltas, sondadas } = armarConSonda(['no'], [], null);
    const r = await op.recuperar('c-1');
    expect(sondadas).toEqual([]);
    expect(r.map((x) => x.existe)).toEqual(['desconocido']);
    expect(resueltas).toEqual([]);
  });

  it('sonda sin respuesta definitiva no borra la entrada; consultarRecuperadas vuelve a sondear con la misma clave', async () => {
    const { op, resueltas, sondadas } = armarConSonda(['no', 'no'], ['servidor', 'mal-formada']);
    await op.recuperar('c-1');
    expect(op.recuperadas()[0].existe).toBe('desconocido');
    expect(resueltas).toEqual([]);
    expect(await op.consultarRecuperadas()).toBe(0);
    expect(sondadas).toEqual(['k-entrada-41', 'k-entrada-41']);
    expect(op.recuperadas()[0].existe).toBe('no');
    expect(resueltas).toEqual(['op-1']);
  });

  it('«cuerpo distinto»: se consulta otra vez y el 200 dice que sí quedó', async () => {
    const { op, resueltas } = armarConSonda(['no', 'si'], ['cuerpo-distinto']);
    const r = await op.recuperar('c-1');
    expect(r.map((x) => x.existe)).toEqual(['si']);
    expect(resueltas).toEqual(['op-1']);
  });

  it('R3: tras el «no» de la sonda se descarta el envío congelado y no se ofrece repetirlo', async () => {
    const { op, resueltas, sondadas } = armarConSonda(['no'], ['mal-formada']);
    let clave = '';
    await op.enviar({ id: 'op-9', grupo: 'c-9', clase: 'recepcion' }, async (k) => {
      clave = k;
      return respuesta('red') as never;
    });
    expect(op.hayEnvio).toBe(true);
    expect(await op.consultar()).toBe('no');
    expect(sondadas).toEqual([clave]);
    expect(op.hayEnvio).toBe(false);
    expect(await op.reintentar()).toBeNull();
    expect(resueltas).toEqual(['op-9']);
    op.descartar();
  });

  it('un 404 con sonda «desconocido» deja el envío por confirmar y se puede repetir igual', async () => {
    const { op, resueltas } = armarConSonda(['no'], ['servidor']);
    await op.enviar(
      { id: 'op-8', grupo: 'c-8', clase: 'recepcion' },
      async () => respuesta('red') as never,
    );
    expect(await op.consultar()).toBe('desconocido');
    expect(op.hayEnvio).toBe(true);
    expect(op.fase()).toBe('por-confirmar');
    expect(resueltas).toEqual([]);
    op.descartar();
  });
});

/** IT-337: entradas de una pestaña cerrada y varias pestañas que sobreviven, con un gestor de candados compartido. */
describe('OperacionConDiario: una sola pestaña toma lo abandonado (IT-337)', () => {
  const OP: D = { id: 'op-337', grupo: 'c-337', clase: 'devolucion' };
  let restaurar: (() => void) | null = null;
  afterEach(() => {
    restaurar?.();
    restaurar = null;
  });

  function gestor() {
    const tomados = new Set<string>();
    const candados: CandadosLike = {
      async request(nombre, _, cuando) {
        await Promise.resolve();
        if (tomados.has(nombre)) return cuando(null);
        tomados.add(nombre);
        try {
          return await cuando({});
        } finally {
          tomados.delete(nombre);
        }
      },
      query: async () => ({ held: [...tomados].map((name) => ({ name })) }),
    };
    return { candados, tomados };
  }

  function escenario(
    opciones: { candados?: CandadosLike; viva?: boolean | null; clave?: string } = {},
  ) {
    const g = gestor();
    const candados = opciones.candados ?? g.candados;
    const anterior = usarPestana({
      dueno: () => 'superviviente',
      lista: Promise.resolve(),
      vivaDe: async (d) =>
        d !== 'cerrada' ? true : opciones.viva === undefined ? false : opciones.viva,
    });
    Object.defineProperty(navigator, 'locks', { configurable: true, value: candados });
    restaurar = () => {
      usarPestana(anterior);
      Reflect.deleteProperty(navigator, 'locks');
    };
    const diario = { dueno: 'cerrada' as string | null, clave: opciones.clave ?? 'k-337' };
    const tomas: string[] = [];
    const consultas: string[] = [];
    const r = diferida<Respuesta>();
    const entrada = () => ({ id: OP.id, dueno: diario.dueno!, clave: diario.clave, datos: OP });
    const abrir = async (
      pestana: string,
      vista: () => ReturnType<typeof entrada>[] = () =>
        diario.dueno !== null && diario.dueno !== pestana ? [entrada()] : [],
    ) => {
      const op = new OperacionConDiario<D, never>({
        usuarioId: () => 'ana',
        consulta: () => (consultas.push(pestana), r.pedir()),
        idDe: (d) => d.id,
        grupoDe: (d) => d.grupo,
        claseDe: (d) => d.clase,
        anotar: () => undefined,
        renovarLatido: () => undefined,
        sinResolver: () => [],
        deOtraPestana: vista,
        // Como el diario real: con `abandonada` no mira de quién es.
        tomar: () => {
          tomas.push(pestana);
          diario.dueno = pestana;
          return true;
        },
        resolver: () => {
          if (diario.dueno === pestana) diario.dueno = null;
        },
        intervaloDelLatidoMs: 1000,
      });
      await op.recuperar(OP.grupo);
      expect(op.fase()).toBe('otra-pestana');
      return op;
    };
    return { abrir, diario, entrada, tomas, consultas, r, tomados: g.tomados };
  }

  const asentar = () => new Promise((r) => setTimeout(r, 0));

  it('dos pestañas comprueban a la vez: solo una la toma y la consulta; la otra espera y luego queda libre', async () => {
    const e = escenario();
    const a = await e.abrir('a');
    const b = await e.abrir('b');
    const deA = a.consultar();
    const deB = b.consultar();
    await e.r.pedida;
    await asentar();
    expect(e.tomas).toHaveLength(1);
    expect(e.consultas).toHaveLength(1);
    const [gana, pierde] = e.tomas[0] === 'a' ? [a, b] : [b, a];
    expect(pierde.fase()).toBe('otra-pestana');
    expect(pierde.recuperadas()).toEqual([]);
    e.r.responder(fallo('no-existe'));
    await Promise.all([deA, deB]);
    expect(gana.recuperadas().map((x) => x.existe)).toEqual(['no']);
    expect(gana.fase()).toBe('libre');
    await pierde.consultar();
    expect(pierde.fase()).toBe('libre');
    expect(e.consultas).toHaveLength(1);
  });

  it('una pestaña que aún lee el diario de antes de la toma tampoco la toma', async () => {
    const e = escenario();
    const a = await e.abrir('a');
    const vieja = e.entrada();
    const b = await e.abrir('b', () => [vieja]);
    const deA = a.consultar();
    await e.r.pedida;
    await b.consultar();
    expect(e.tomas).toEqual(['a']);
    expect(e.consultas).toEqual(['a']);
    e.r.responder(fallo('sin-red'));
    await deA;
  });

  it('si la entrada cambió de dueño o de clave mientras se pedían los candados, no se toma', async () => {
    for (const cambio of [{ dueno: 'otra-viva' }, { clave: 'k-nueva' }]) {
      const e = escenario();
      const vieja = e.entrada();
      let lecturas = 0;
      // Al abrir y al empezar a comprobar se ve la entrada abandonada; después ya cambió.
      const a = await e.abrir('a', () => (++lecturas <= 2 ? [vieja] : [{ ...vieja, ...cambio }]));
      await a.consultar();
      expect(e.tomas).toEqual([]);
      expect(e.consultas).toEqual([]);
      restaurar?.();
      restaurar = null;
    }
  });

  it('si la dueña volvió (su candado está tomado otra vez), no se le quita', async () => {
    const e = escenario();
    const a = await e.abrir('a');
    e.tomados.add('pos-pestana-cerrada');
    await a.consultar();
    expect(e.tomas).toEqual([]);
    expect(a.fase()).toBe('otra-pestana');
  });

  it('si los candados fallan al pedirlos, no se toma: se conserva la espera', async () => {
    const e = escenario({
      candados: {
        request: () => Promise.reject(new Error('SecurityError')),
        query: async () => ({ held: [] }),
      },
    });
    const a = await e.abrir('a');
    await expect(a.consultar()).resolves.toBe('desconocido');
    expect(e.tomas).toEqual([]);
    expect(a.fase()).toBe('otra-pestana');
  });

  it('sin Web Locks (no se sabe si la dueña vive) se conserva la espera', async () => {
    const e = escenario({ viva: null });
    const a = await e.abrir('a');
    await a.consultar();
    expect(e.tomas).toEqual([]);
    expect(a.fase()).toBe('otra-pestana');
  });

  it('comprobar dos veces seguidas en la misma pestaña no la libera mientras la primera consulta', async () => {
    const e = escenario();
    const a = await e.abrir('a');
    const primera = a.consultar();
    await e.r.pedida;
    await a.consultar();
    expect(a.fase()).toBe('otra-pestana');
    expect(e.consultas).toEqual(['a']);
    e.r.responder(fallo('no-existe'));
    await primera;
    expect(a.fase()).toBe('libre');
  });

  it('descartada mientras pide los candados: no toma nada', async () => {
    const g = gestor();
    let pedido!: () => void;
    const pedida = new Promise<void>((r) => (pedido = r));
    const e = escenario({
      candados: {
        request: (n, o, cuando) => (pedido(), g.candados.request(n, o, cuando)),
        query: g.candados.query,
      },
    });
    const a = await e.abrir('a');
    const comprobando = a.consultar();
    await pedida;
    a.descartar();
    await comprobando;
    await asentar();
    expect(e.tomas).toEqual([]);
  });
});
