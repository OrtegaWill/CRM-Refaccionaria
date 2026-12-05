import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { campoPorEtiqueta, capa, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { VEN, configurarVen } from '../../pruebas/ven';
import { SaldoFavorDialogo } from './saldo-favor-dialogo';

/** IT-328 T3 (diseno-interfaz §4 y §7; regla dura 11): la aplicación de saldo a favor no se pierde al cerrar. */
const DOC = {
  id: 'doc-1',
  folio: 'A-000777',
  estado: 'confirmado',
  moneda: 'MXN',
  saldoPorPagar: 500,
  version: 4,
  lineas: [],
};
const APLICAR = `${VEN}/documentos/doc-1/aplicar-saldo-favor`;
const esperar = (ms = 20) => new Promise((r) => setTimeout(r, ms));

async function abrir() {
  const ctl = configurarVen();
  await conSesion(ctl, permisos('pos.cobro.registrar', 'fin.abono.registrar'));
  const ref = TestBed.inject(SuperposicionServicio).abrirDialogo(SaldoFavorDialogo, {
    titulo: 'Saldo a favor',
    datos: { documentoId: 'doc-1', folio: 'A-000777', clienteId: 't-1' },
  });
  const cierres: unknown[] = [];
  ref.cerrado.subscribe((r) => cierres.push(r));
  await esperar();
  ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOC);
  ctl
    .expectOne((r) => r.url.endsWith('/fin/saldos-favor'))
    .flush({ datos: [], pagina: 1, tamano: 1, total: 1, saldoTotal: 120 });
  await esperar();
  const campo = () => campoPorEtiqueta(capa(), 'Importe a aplicar')!;
  const cancelar = () =>
    Array.from(capa().querySelectorAll('button')).find(
      (b) => b.textContent?.trim() === 'Cancelar',
    )!;
  /** Los tres caminos de quien descarta: Esc, la X y «Cancelar». */
  const intentarCerrar = async () => {
    capa()
      .querySelector('.ui-dialogo')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    (capa().querySelector('button[aria-label="Cerrar"]') as HTMLButtonElement).click();
    cancelar().click();
    await esperar();
  };
  /** Enter en un campo es el envío de su formulario (jsdom no lo simula). */
  const enter = async () => {
    const formulario = campo().closest('form');
    expect(formulario?.querySelector('button[type="submit"]')).toBeTruthy();
    formulario!.requestSubmit();
    await esperar();
  };
  return { ctl, cierres, campo, cancelar, intentarCerrar, enter };
}

describe('IT-328 T3: diálogo de saldo a favor', () => {
  afterEach(() => limpiar());

  it('Enter en «Importe a aplicar» envía una sola vez', async () => {
    const m = await abrir();
    escribir(m.campo(), '80.50');
    await esperar();
    await m.enter();
    await m.enter();
    const pedidos = m.ctl.match(APLICAR);
    expect(pedidos).toHaveLength(1);
    expect(pedidos[0]!.request.body).toEqual({
      aplicacionId: expect.any(String),
      importe: 80.5,
      version: 4,
    });
  });

  it('Enter con un importe mayor que lo disponible no envía', async () => {
    const m = await abrir();
    escribir(m.campo(), '120.01');
    await esperar();
    await m.enter();
    m.ctl.expectNone(APLICAR);
  });

  it('en vuelo y sin respuesta no se cierra; resuelta la aplicación, sí', async () => {
    const m = await abrir();
    escribir(m.campo(), '80');
    await esperar();
    await m.enter();
    const q = m.ctl.expectOne(APLICAR);
    expect(m.cancelar().disabled).toBe(true);
    await m.intentarCerrar();
    expect(m.cierres).toEqual([]);
    q.error(new ProgressEvent('error'));
    await esperar();
    expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(m.cancelar().disabled).toBe(true);
    await m.intentarCerrar();
    expect(m.cierres).toEqual([]);
    (capa().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await esperar();
    m.ctl
      .expectOne(APLICAR)
      .flush({ codigo: 'ven.documento.sin_saldo' }, { status: 422, statusText: 'x' });
    await esperar();
    m.ctl.expectOne(`${VEN}/documentos/doc-1`).flush(DOC);
    m.ctl.match((r) => r.url.endsWith('/fin/saldos-favor'));
    await esperar();
    expect(m.cancelar().disabled).toBe(false);
    m.cancelar().click();
    await esperar();
    expect(m.cierres).toEqual([false]);
  });
});
