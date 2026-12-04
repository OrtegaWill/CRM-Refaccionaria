import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { AVISO_SIN_DIARIO, AVISO_SIN_SESION } from '@nucleo/comun/operacion-con-diario';
import { PosServicio } from '@nucleo/pos';
import { VentasServicio } from '@nucleo/ventas';
import { conSesion, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { configurarVen } from '../../pruebas/ven';
import { ControladorDeCobro } from './cobro';

const CUERPO = {
  documentoTipo: 'ven.documento' as const,
  documentoId: 'doc-1',
  pagos: [{ pagoId: 'pg-1', formaPagoId: 'EFE', importe: 100 }],
};
const esperar = () => new Promise((r) => setTimeout(r, 20));

function llenar(): void {
  const escribirDeVerdad = Storage.prototype.setItem;
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (this: Storage, k, v) {
    if (k.startsWith('pestana.')) return escribirDeVerdad.call(this, k, v);
    throw new DOMException('lleno', 'QuotaExceededError');
  });
}

describe('Cobro sin espacio (SPEC-POS-001, DEC-195 y DEC-196)', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
    localStorage.clear();
    sessionStorage.clear();
  });

  async function montar() {
    const ctl = configurarVen();
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    const c = new ControladorDeCobro(
      TestBed.inject(PosServicio),
      TestBed.inject(VentasServicio),
      () => TestBed.inject(SesionServicio).usuario(),
    );
    return { ctl, c };
  }

  it('CP-POS-56: si el diario no se pudo escribir, el cobro no se envía', async () => {
    const { ctl, c } = await montar();
    llenar();
    void c.cobrarDocumento(CUERPO);
    await esperar();
    ctl.expectNone(() => true);
    expect(c.error()?.mensaje).toBe(AVISO_SIN_DIARIO);
    expect(c.fase()).toBe('captura');
    expect(c.hayEnvio).toBe(false);
  });

  it('CP-POS-56: sin usuario en sesión el cobro no se envía (no se podría anotar)', async () => {
    const ctl = configurarVen();
    const c = new ControladorDeCobro(
      TestBed.inject(PosServicio),
      TestBed.inject(VentasServicio),
      () => null,
    );
    void c.cobrarDocumento(CUERPO);
    await esperar();
    ctl.expectNone(() => true);
    expect(c.error()?.mensaje).toBe(AVISO_SIN_SESION);
    expect(c.hayEnvio).toBe(false);
  });

  it('CP-POS-56: lo que ya salió se repite aunque después se llene', async () => {
    const { ctl, c } = await montar();
    void c.cobrarDocumento(CUERPO);
    await esperar();
    ctl.expectOne(() => true).error(new ProgressEvent('error'), { status: 0 });
    await esperar();
    llenar();
    void c.reintentar();
    await esperar();
    ctl.expectOne(() => true).error(new ProgressEvent('error'), { status: 0 });
    c.descartar();
  });
});
