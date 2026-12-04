import { DestinoDeEnvio, EnvioCongelado, ResultadoEnviable } from './envio-congelado';

const ok: ResultadoEnviable = { ok: true };
const sinRed: ResultadoEnviable = { ok: false, error: { clase: 'sin-red' } };
const servidor: ResultadoEnviable = { ok: false, error: { clase: 'servidor' } };
const conflicto: ResultadoEnviable = {
  ok: false,
  error: { clase: 'version', codigo: 'core.version_obsoleta' },
};
const enProceso: ResultadoEnviable = {
  ok: false,
  error: { clase: 'conflicto', codigo: 'core.idempotencia.en_proceso' },
};
const regla: ResultadoEnviable = { ok: false, error: { clase: 'regla' } };

describe('Envío congelado (IT-030, revisión)', () => {
  it('sin respuesta queda por confirmar y el reintento lleva la MISMA clave y la misma llamada', async () => {
    const claves: string[] = [];
    const respuestas = [sinRed, sinRed, ok];
    const e = new EnvioCongelado<string, ResultadoEnviable>();
    const r1 = await e.enviar(
      'datos',
      async (k) => (claves.push(k), respuestas.shift() as ResultadoEnviable),
    );
    expect(r1?.destino).toBe('por-confirmar');
    expect(e.porConfirmar()).toBe(true);
    expect((await e.reintentar())?.destino).toBe('por-confirmar'); // vuelve a perderse
    expect((await e.reintentar())?.destino).toBe('aplicado');
    expect(new Set(claves).size).toBe(1);
    expect(claves).toHaveLength(3);
    expect(e.porConfirmar()).toBe(false);
  });

  it('con un envío por confirmar no sale ninguno nuevo', async () => {
    const e = new EnvioCongelado<string, ResultadoEnviable>();
    await e.enviar('uno', async () => servidor);
    const nuevo = vi.fn(async () => ok);
    expect(await e.enviar('dos', nuevo)).toBeNull();
    expect(nuevo).not.toHaveBeenCalled();
  });

  it('409 o 422 al reintentar: no se aplicó, se descarta y se devuelven los datos', async () => {
    for (const definitiva of [conflicto, regla]) {
      const f = new EnvioCongelado<{ n: number }, ResultadoEnviable>();
      let primera = true;
      await f.enviar({ n: 2 }, async () => {
        if (primera) {
          primera = false;
          return sinRed;
        }
        return definitiva;
      });
      const r = await f.reintentar();
      expect(r?.destino).toBe('no-aplicado');
      expect(r?.datos).toEqual({ n: 2 });
      expect(f.porConfirmar()).toBe(false);
    }
  });

  it('una respuesta definitiva en el primer intento no congela nada', async () => {
    const e = new EnvioCongelado<string, ResultadoEnviable>();
    expect((await e.enviar('x', async () => conflicto))?.destino).toBe('no-aplicado');
    expect(e.porConfirmar()).toBe(false);
    expect((await e.enviar('y', async () => ok))?.destino).toBe('aplicado');
  });

  it('descartar (fin de sesión) suelta el envío', async () => {
    const e = new EnvioCongelado<string, ResultadoEnviable>();
    await e.enviar('x', async () => sinRed);
    e.descartar();
    expect(e.porConfirmar()).toBe(false);
    expect(await e.reintentar()).toBeNull();
  });

  /** Cada respuesta, como primer envío y como reintento, con su destino (IT-030, revisión). */
  const TABLA: [string, ResultadoEnviable, DestinoDeEnvio, DestinoDeEnvio][] = [
    ['2xx', ok, 'aplicado', 'aplicado'],
    ['red caída o tiempo agotado', sinRed, 'por-confirmar', 'por-confirmar'],
    ['408, 429, 502, 503, 504 y demás 5xx', servidor, 'por-confirmar', 'por-confirmar'],
    ['409 en_proceso (el original sigue corriendo)', enProceso, 'por-confirmar', 'por-confirmar'],
    ['401 sesión', { ok: false, error: { clase: 'sesion' } }, 'no-aplicado', 'por-confirmar'],
    [
      '401 credenciales',
      { ok: false, error: { clase: 'credenciales' } },
      'no-aplicado',
      'por-confirmar',
    ],
    ['403 permiso', { ok: false, error: { clase: 'permiso' } }, 'no-aplicado', 'por-confirmar'],
    ['404', { ok: false, error: { clase: 'no-existe' } }, 'no-aplicado', 'no-aplicado'],
    [
      '409 otro (transición)',
      { ok: false, error: { clase: 'conflicto', codigo: 'inv.conteo.transicion_invalida' } },
      'no-aplicado',
      'no-aplicado',
    ],
    ['409 versión obsoleta', conflicto, 'no-aplicado', 'no-aplicado'],
    ['422', regla, 'no-aplicado', 'no-aplicado'],
    ['428', { ok: false, error: { clase: 'autorizacion' } }, 'no-aplicado', 'no-aplicado'],
  ];

  it.each(TABLA)('%s: primer envío y reintento', async (_nombre, respuesta, primero, reintento) => {
    const e = new EnvioCongelado<string, ResultadoEnviable>();
    const r1 = await e.enviar('x', async () => respuesta);
    expect(r1?.destino, 'primer envío').toBe(primero);
    // El reintento se prueba sobre un envío que ya quedó por confirmar (sin respuesta) y luego recibe la respuesta.
    const f = new EnvioCongelado<string, ResultadoEnviable>();
    let primera = true;
    await f.enviar('x', async () => {
      if (primera) {
        primera = false;
        return sinRed;
      }
      return respuesta;
    });
    const r2 = await f.reintentar();
    expect(r2?.destino, 'reintento').toBe(reintento);
    expect(f.porConfirmar()).toBe(reintento === 'por-confirmar');
  });

  it('un 403 al reintentar no libera el envío: con el permiso devuelto, el mismo envío se aplica', async () => {
    const claves: string[] = [];
    const respuestas = [sinRed, { ok: false, error: { clase: 'permiso' } }, ok];
    const e = new EnvioCongelado<string, ResultadoEnviable>();
    await e.enviar('x', async (k) => (claves.push(k), respuestas.shift() as ResultadoEnviable));
    expect((await e.reintentar())?.destino).toBe('por-confirmar');
    expect((await e.reintentar())?.destino).toBe('aplicado');
    expect(new Set(claves).size).toBe(1);
  });
});

describe('Envío congelado descartado en el aire (IT-182)', () => {
  it('la respuesta tardía no vuelve a dejarlo por confirmar ni entrega datos nulos', async () => {
    for (const tardia of [ok, sinRed, regla]) {
      const e = new EnvioCongelado<{ n: number }, ResultadoEnviable>();
      let responder!: (r: ResultadoEnviable) => void;
      const enviado = e.enviar({ n: 1 }, () => new Promise((r) => (responder = r)));
      e.descartar();
      responder(tardia);
      expect(await enviado).toBeNull();
      expect(e.porConfirmar()).toBe(false);
      expect(await e.reintentar()).toBeNull();
    }
  });

  it('la del reintento tampoco, y no estorba a un envío nuevo', async () => {
    const e = new EnvioCongelado<string, ResultadoEnviable>();
    let responder!: (r: ResultadoEnviable) => void;
    let veces = 0;
    await e.enviar('uno', () =>
      ++veces === 1 ? Promise.resolve(sinRed) : new Promise((r) => (responder = r)),
    );
    const repetido = e.reintentar();
    e.descartar();
    await e.enviar('dos', async () => servidor);
    responder(ok);
    expect(await repetido).toBeNull();
    expect(e.porConfirmar()).toBe(true);
    expect((await e.reintentar())?.datos).toBe('dos');
  });
});
