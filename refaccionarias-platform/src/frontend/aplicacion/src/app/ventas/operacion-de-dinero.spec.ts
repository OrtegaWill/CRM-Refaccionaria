import { AVISO_SIN_DIARIO, AVISO_SIN_SESION } from '@nucleo/comun/operacion-con-diario';
import { OperacionDeDinero } from './operacion-de-dinero';
import type { DatosDeOperacion } from './operacion-de-dinero';

const datos: DatosDeOperacion = {
  tipo: 'devolucion',
  operacionId: 'op-1',
  documentoId: 'doc-1',
  pagoIds: ['pago-1'],
};
const sinSonda = async () => ({
  ok: false as const,
  error: { clase: 'servidor' as const, mensaje: '', recargar: false },
});
const nueva = () =>
  new OperacionDeDinero(
    () => 'ana',
    async () => ({ ok: true as const, valor: null }),
    sinSonda,
  );
function llenar(): void {
  const escribirDeVerdad = Storage.prototype.setItem;
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (this: Storage, k, v) {
    if (k.startsWith('pestana.')) return escribirDeVerdad.call(this, k, v);
    throw new DOMException('lleno', 'QuotaExceededError');
  });
}

describe('Devolución de dinero sin espacio (SPEC-POS-001, DEC-195 y DEC-196)', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
    sessionStorage.clear();
  });

  it('CP-POS-56: sin poder escribir el diario no se envía', async () => {
    llenar();
    const llamada = vi.fn(async () => ({ ok: true as const }));
    const op = nueva();
    const r = await op.enviar(datos, llamada);
    expect(llamada).not.toHaveBeenCalled();
    expect(r?.destino).toBe('no-aplicado');
    expect((r?.resultado as { error?: { mensaje?: string } }).error?.mensaje).toBe(
      AVISO_SIN_DIARIO,
    );
    expect(op.fase()).toBe('libre');
  });

  it('CP-POS-56: sin usuario en sesión la devolución de dinero no se envía', async () => {
    const llamada = vi.fn(async () => ({ ok: true as const }));
    const op = new OperacionDeDinero(
      () => null,
      async () => ({ ok: true as const, valor: null }),
      sinSonda,
    );
    const r = await op.enviar(datos, llamada);
    expect(llamada).not.toHaveBeenCalled();
    expect(r?.destino).toBe('no-aplicado');
    expect((r?.resultado as { error?: { mensaje?: string } }).error?.mensaje).toBe(
      AVISO_SIN_SESION,
    );
  });

  it('CP-POS-56: lo que ya salió se puede repetir aunque después se llene', async () => {
    const llamada = vi.fn(async () => ({ ok: false as const, error: { clase: 'sin-red' } }));
    const op = nueva();
    await op.enviar(datos, llamada);
    llenar();
    await op.reintentar();
    expect(llamada).toHaveBeenCalledTimes(2);
    op.descartar();
  });
});
