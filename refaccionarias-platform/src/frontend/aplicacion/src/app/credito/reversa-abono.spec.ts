import { TestBed } from '@angular/core/testing';
import { usarPestana } from '@nucleo/comun/diario-de-envios';
import type { Pestana } from '@nucleo/comun/pestana';
import { AVISO_SIN_DIARIO } from '@nucleo/comun/operacion-con-diario';
import { DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { API, asentar, configurar, conSesion, limpiar } from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { POS } from '../../pruebas/ven';
import { ABONO } from './datos-de-prueba';
import { ReversaAbono } from './reversa-abono';

const MIA: Pestana = { dueno: () => 'mia', lista: Promise.resolve(), vivaDe: async () => null };

describe('Reversa de abono sin espacio (SPEC-POS-001, DEC-196)', () => {
  let anterior: Pestana;
  beforeEach(() => {
    localStorage.clear();
    anterior = usarPestana(MIA);
  });
  afterEach(() => {
    vi.restoreAllMocks();
    usarPestana(anterior);
    limpiar();
  });

  it('CP-POS-56: sin poder escribir el diario no sale el dinero de la reversa', async () => {
    const ctl = configurar([], { banderas: { venPos: true, fin: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { abono: ABONO } },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const f = TestBed.createComponent(ReversaAbono);
    f.detectChanges();
    await asentar(f);
    ctl
      .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
      .flush({
        pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', reembolsable: 400, referencia: null }],
        turnoActual: { abierto: true, deDiaAnterior: false },
      });
    ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`).flush(pagina([], 200));
    await asentar(f);
    const escribirDeVerdad = Storage.prototype.setItem;
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (this: Storage, k, v) {
      if (k.startsWith('pestana.')) return escribirDeVerdad.call(this, k, v);
      throw new DOMException('lleno', 'QuotaExceededError');
    });
    const c = f.componentInstance as unknown as {
      motivoId: { set(v: string): void };
      error: () => { mensaje: string } | null;
      revertir(e: Event): Promise<void>;
    };
    c.motivoId.set('mo-1');
    void c.revertir(new Event('submit'));
    await asentar(f);
    ctl.expectNone(`${POS}/reembolsos`);
    expect(c.error()?.mensaje).toBe(AVISO_SIN_DIARIO);
  });
});
