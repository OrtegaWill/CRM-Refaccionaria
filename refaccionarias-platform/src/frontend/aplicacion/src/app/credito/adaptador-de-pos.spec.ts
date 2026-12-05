import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import type { RutaDeSonda } from '@nucleo/comun/sonda-de-clave';
import type { PosServicio } from '@nucleo/pos';

import { adaptadorDePos } from './adaptador-de-pos';

const NO_REGISTRADO: ResultadoApi<unknown> = {
  ok: false,
  error: { tipo: 'cliente', estado: 400, codigo: 'core.peticion_mal_formada' },
} as unknown as ResultadoApi<unknown>;

function posFalso() {
  const sondas: { ruta: RutaDeSonda; clave: string }[] = [];
  const pos = {
    consultarPago: (id: string) => Promise.resolve({ ok: true, valor: { pagoId: id } }),
    sondar: (ruta: RutaDeSonda, clave: string) => {
      sondas.push({ ruta, clave });
      return Promise.resolve(NO_REGISTRADO);
    },
  } as unknown as PosServicio;
  return { pos, sondas };
}

const enviar = () => Promise.resolve({ ok: true, valor: {} } as unknown as ResultadoApi<unknown>);

describe('adaptadorDePos (H8, DEC-214)', () => {
  it('sin ruta no ofrece sonda: el controlador sigue sin sondear, como antes', () => {
    const { pos } = posFalso();
    const a = adaptadorDePos(pos, enviar) as Partial<Pick<PosServicio, 'sondar'>>;
    expect(a.sondar).toBeUndefined();
  });

  it('C4/R5: la reversa de abono sondea /pos/reembolsos aunque el controlador pida /pos/cobros', async () => {
    const { pos, sondas } = posFalso();
    const a = adaptadorDePos(pos, enviar, { tipo: 'reembolso' });
    const r = await a.sondar({ tipo: 'cobro' }, 'clave-reversa-7');
    expect(sondas).toEqual([{ ruta: { tipo: 'reembolso' }, clave: 'clave-reversa-7' }]);
    expect(r).toBe(NO_REGISTRADO);
  });

  it('R5: el abono sondea /pos/cobros con la misma clave', async () => {
    const { pos, sondas } = posFalso();
    const a = adaptadorDePos(pos, enviar, { tipo: 'cobro' });
    await a.sondar({ tipo: 'venta' }, 'clave-abono-3');
    expect(sondas).toEqual([{ ruta: { tipo: 'cobro' }, clave: 'clave-abono-3' }]);
  });

  it('envía con el enviador dado y consulta el pago con el servicio de caja', async () => {
    const { pos } = posFalso();
    const envios: string[] = [];
    const a = adaptadorDePos(
      pos,
      (_c, k) => {
        envios.push(k);
        return enviar();
      },
      { tipo: 'reembolso' },
    );
    await a.cobrarDocumento({} as never, 'k-1');
    expect(envios).toEqual(['k-1']);
    expect(await a.consultarPago('pago-9')).toEqual({
      ok: true,
      valor: { pagoId: 'pago-9' },
    } as never);
  });
});
