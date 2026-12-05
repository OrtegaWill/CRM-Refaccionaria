import { TestBed } from '@angular/core/testing';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import {
  INV,
  SALDO_A,
  configurarInv,
  responderAlmacenes,
  responderMotivos,
} from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Existencias } from './existencias';

const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('[role="alertdialog"]') as HTMLElement | null;

describe('IT-330, K2: el movimiento manual no se cierra con el envío en vuelo', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('Esc, la X, el fondo y «Cancelar» no cierran; tras el corte se reintenta con la misma clave', async () => {
    const ctl = configurarInv();
    await conSesion(
      ctl,
      permisos('inv.existencia.consultar', 'inv.movimiento.registrar', 'cat.costo.consultar'),
    );
    const f = TestBed.createComponent(Existencias);
    f.detectChanges();
    responderAlmacenes(ctl);
    ctl.expectOne(`${INV}/saldos?pagina=1&tamano=50`).flush(pagina([SALDO_A]));
    const esperar = () => asentar(f);
    await esperar();
    boton(f.nativeElement, 'Registrar movimiento de Concepto de prueba uno')?.click();
    await esperar();
    responderMotivos(ctl);
    await esperar();
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '1');
    (
      panel().querySelectorAll('ui-selector')[1].querySelector('[role="combobox"]') as HTMLElement
    ).click();
    await esperar();
    (capa().querySelector('[role="option"]') as HTMLElement).click();
    await esperar();
    boton(panel(), 'Registrar movimiento')?.click();
    await esperar();
    const q = ctl.expectOne(`${INV}/movimientos`);

    expect(boton(panel(), 'Cancelar')?.disabled).toBe(true);
    panel().dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );
    await esperar();
    const x = panel().querySelector<HTMLButtonElement>('button[aria-label^="Cerrar"]');
    expect(x).not.toBeNull();
    x?.click();
    await esperar();
    (document.querySelector('.cdk-overlay-backdrop') as HTMLElement).click();
    await esperar();
    expect(panel()).not.toBeNull();
    expect(dialogo()).toBeNull();

    q.error(new ProgressEvent('error'));
    await esperar();
    boton(panel(), 'Cancelar')?.click();
    await esperar();
    expect(dialogo()?.textContent).toContain('Hay una captura sin guardar');
    boton(dialogo() as HTMLElement, 'Cancelar')?.click();
    await esperar();
    boton(panel(), 'Reintentar')?.click();
    await esperar();
    const r = ctl.expectOne(`${INV}/movimientos`);
    expect(r.request.headers.get('Idempotency-Key')).toBe(q.request.headers.get('Idempotency-Key'));
    expect(r.request.body).toEqual(q.request.body);
  });
});
