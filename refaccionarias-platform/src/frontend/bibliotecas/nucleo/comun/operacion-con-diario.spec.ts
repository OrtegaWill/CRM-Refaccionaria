import { usarPestana } from '@nucleo/comun/diario-de-envios';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { OperacionConDiario } from './operacion-con-diario';
import type { AdaptadorDeDiario } from './operacion-con-diario';
import { CODIGO_PLAZO_VENCIDO, MENSAJE_SIN_CONTESTACION, type ResultadoApi } from './llamar-api';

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

/** IT-244 ciclo 2: tras un vencimiento, un 404 no dice «no registrada»; solo se repite el mismo envío. */
describe('OperacionConDiario: vencido y después 404 (IT-244, ciclo 2)', () => {
  const vencido: ResultadoApi<unknown> = {
    ok: false as const,
    error: {
      clase: 'sin-red',
      codigo: CODIGO_PLAZO_VENCIDO,
      mensaje: MENSAJE_SIN_CONTESTACION,
      recargar: false,
    },
  };
  const caida: ResultadoApi<unknown> = {
    ok: false,
    error: { clase: 'sin-red', mensaje: '', recargar: false },
  };

  it('vencido y después 404 no habilita cancelar ni capturar otra; solo repetir con la misma clave', async () => {
    const { op, resueltas } = armar(['no', 'no']);
    const claves: string[] = [];
    const respuestas: ResultadoApi<unknown>[] = [vencido, { ok: true, valor: {} }];
    const datos: D = { id: 'op-9', grupo: 'c-9', clase: 'devolucion' };
    const llamada = (k: string) => {
      claves.push(k);
      return Promise.resolve(respuestas.shift() as never);
    };
    expect((await op.enviar(datos, llamada))?.destino).toBe('por-confirmar');
    expect(op.vencida()).toBe(true);
    expect(await op.consultar()).toBe('desconocido');
    expect(op.fase()).toBe('por-confirmar');
    expect(op.vencida()).toBe(true);
    // Ni cancelar ni capturar otra.
    op.cancelarEnvio();
    expect(op.fase()).toBe('por-confirmar');
    expect(op.hayEnvio).toBe(true);
    const otra = vi.fn();
    expect(await op.enviar({ id: 'op-10', grupo: 'c-9', clase: 'devolucion' }, otra)).toBeNull();
    expect(otra).not.toHaveBeenCalled();
    expect(resueltas).toEqual([]);
    // Lo único que sale es el mismo envío, con la misma clave; su respuesta lo resuelve.
    expect((await op.reintentar())?.destino).toBe('aplicado');
    expect(claves).toHaveLength(2);
    expect(claves[1]).toBe(claves[0]);
    expect(op.fase()).toBe('libre');
    expect(op.vencida()).toBe(false);
    expect(resueltas).toEqual(['op-9']);
  });

  it('una caída de red (sin vencimiento) y después 404 sigue siendo «no registrada»', async () => {
    const { op } = armar(['no']);
    const datos: D = { id: 'op-11', grupo: 'c-11', clase: 'devolucion' };
    await op.enviar(datos, () => Promise.resolve(caida as never));
    expect(await op.consultar()).toBe('no');
    expect(op.fase()).toBe('no-registrada');
  });

  it('vencida y descartada: al volver a abrir, el 404 de la recuperada queda «desconocido» y bloquea', async () => {
    const { op, resueltas } = armar(['no']);
    const datos: D = { id: 'op-1', grupo: 'c-1', clase: 'devolucion' };
    await op.enviar(datos, () => Promise.resolve(vencido as never));
    op.descartar();
    const otra = armar(['no']);
    await otra.op.recuperar('c-1');
    expect(otra.op.recuperadas()[0].existe).toBe('desconocido');
    expect(otra.resueltas).toEqual([]);
    expect(otra.op.bloqueaA({ id: 'op-2', grupo: 'c-1', clase: 'devolucion' })).toBe(true);
    expect(resueltas).toEqual([]);
  });
});

/**
 * IT-244, decisión tras el segundo fallo: la marca de vencido vive en la entrada del diario. Recargar (aquí, olvidar la
 * memoria de los módulos con `vi.resetModules`) no la borra: un 404 de la recuperada sigue siendo «desconocido».
 */
describe('OperacionConDiario: vencido, recarga y 404 (IT-244, marca en el diario)', () => {
  interface E {
    readonly usuarioId: string;
    readonly clave: string;
    readonly dueno: string;
    readonly latido: number;
    readonly operacionId: string;
    readonly grupo: string;
  }
  const ALMACEN = 'prueba.diario-244';
  const vencido: ResultadoApi<unknown> = {
    ok: false,
    error: { clase: 'sin-red', codigo: CODIGO_PLAZO_VENCIDO, mensaje: '', recargar: false },
  };
  const noEsta: ResultadoApi<unknown> = {
    ok: false,
    error: { clase: 'no-existe', mensaje: '', recargar: false },
  };
  const guardado = () =>
    JSON.parse(localStorage.getItem(ALMACEN) ?? '[]') as Record<string, unknown>[];

  afterEach(() => {
    localStorage.clear();
    sessionStorage.clear();
  });

  /** Carga los módulos (otra vez, tras `vi.resetModules`) y arma un adaptador sobre un diario real. */
  async function cargar(consultas: ResultadoApi<unknown>[], dueno?: string) {
    const env = await import('./diario-de-envios');
    // La pestaña recargada conserva su dueño (la original ya no vive): sin esto se tomaría por un duplicado.
    if (dueno)
      env.usarPestana({ dueno: () => dueno, lista: Promise.resolve(), vivaDe: async () => null });
    const { OperacionConDiario: Op } = await import('./operacion-con-diario');
    const diario = env.crearDiario<E>({
      claveDeAlmacen: ALMACEN,
      idDe: (e) => e.operacionId,
      validar: (x) => env.esTexto(x['operacionId'], 64) && env.esTexto(x['grupo'], 64),
    });
    const aDatos = (e: E) => ({
      id: e.operacionId,
      dueno: e.dueno,
      datos: { id: e.operacionId, grupo: e.grupo, clase: 'devolucion' as const },
    });
    const adaptador: AdaptadorDeDiario<D> = {
      usuarioId: () => 'ana',
      consulta: () => Promise.resolve(consultas.shift() ?? noEsta),
      idDe: (d) => d.id,
      grupoDe: (d) => d.grupo,
      claseDe: (d) => d.clase,
      anotar: (u, d, clave) =>
        diario.anotar({ usuarioId: u, clave, operacionId: d.id, grupo: d.grupo }),
      renovarLatido: (id) => diario.renovarLatido(id),
      sinResolver: (u, g) => diario.sinResolver(u, undefined, (e) => e.grupo === g).map(aDatos),
      deOtraPestana: (u, g) => diario.deOtraPestana(u, undefined, (e) => e.grupo === g).map(aDatos),
      tomar: (id, ahora, abandonada) => diario.tomar(id, ahora, abandonada),
      resolver: (id) => diario.resolver(id),
      intervaloDelLatidoMs: 1000,
    };
    return new Op<D, never>(adaptador);
  }

  it('vencido, recarga y 404: nada se habilita; repetir el mismo envío (misma clave y cuerpo) lo resuelve', async () => {
    const datos: D = { id: 'op-244', grupo: 'c-244', clase: 'devolucion' };
    const claves: string[] = [];
    const cuerpos: unknown[] = [];
    const respuestas: ResultadoApi<unknown>[] = [vencido, { ok: true, valor: {} }];
    const antes = await cargar([]);
    const llamada = (k: string) => {
      claves.push(k);
      cuerpos.push(datos);
      return Promise.resolve(respuestas.shift() as never);
    };
    expect((await antes.enviar(datos, llamada))?.destino).toBe('por-confirmar');
    expect(typeof guardado()[0]['vencidoEn']).toBe('number');
    const dueno = String(guardado()[0]['dueno']);

    // Recarga: la memoria de los módulos se pierde; el diario (localStorage) no.
    vi.resetModules();
    const despues = await cargar([noEsta, noEsta], dueno);
    await despues.recuperar('c-244');
    expect(despues.recuperadas()[0].existe).toBe('desconocido');
    expect(guardado()).toHaveLength(1);
    expect(despues.bloqueaA({ id: 'op-otra', grupo: 'c-244', clase: 'devolucion' })).toBe(true);
    const otra = vi.fn();
    expect(
      await despues.enviar({ id: 'op-otra', grupo: 'c-244', clase: 'devolucion' }, otra),
    ).toBeNull();
    expect(otra).not.toHaveBeenCalled();
    // Volver a consultar con 404 tampoco la libera.
    expect(await despues.consultarRecuperadas()).toBe(1);
    expect(guardado()[0]['vencidoEn']).toBeDefined();

    // El mismo envío, con la misma clave y el mismo cuerpo: la respuesta del servidor lo resuelve y quita la marca.
    expect((await antes.reintentar())?.destino).toBe('aplicado');
    expect(claves).toHaveLength(2);
    expect(claves[1]).toBe(claves[0]);
    expect(cuerpos[1]).toEqual(cuerpos[0]);
    expect(guardado()).toEqual([]);
    expect(await despues.consultarRecuperadas()).toBe(0);
  });

  it('una entrada antigua, sin la marca: tras recargar, el 404 sigue siendo «no registrada»', async () => {
    const op = await cargar([noEsta]);
    const env = await import('./diario-de-envios');
    localStorage.setItem(
      ALMACEN,
      JSON.stringify([
        {
          usuarioId: 'ana',
          clave: 'k-vieja',
          dueno: env.duenoDeEstaPestana(),
          latido: Date.now(),
          operacionId: 'op-vieja',
          grupo: 'c-vieja',
        },
      ]),
    );
    await op.recuperar('c-vieja');
    expect(op.recuperadas()[0].existe).toBe('no');
    expect(guardado()).toEqual([]);
  });
});
