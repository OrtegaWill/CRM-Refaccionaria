import { EnvioCongelado, ResultadoEnviable } from './envio-congelado';

const ok: ResultadoEnviable = { ok: true };
const sinRed: ResultadoEnviable = { ok: false, error: { clase: 'sin-red' } };
const servidor: ResultadoEnviable = { ok: false, error: { clase: 'servidor' } };
const conflicto: ResultadoEnviable = {
  ok: false,
  error: { clase: 'version', codigo: 'core.version_obsoleta' },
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
});
