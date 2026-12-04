import { usarPestana } from '@nucleo/comun/diario-de-envios';
import { describe, expect, it, vi } from 'vitest';
import { OperacionConDiario } from './operacion-con-diario';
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
