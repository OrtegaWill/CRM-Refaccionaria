import { TestBed } from '@angular/core/testing';
import { CapturaServicio, SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { ConfirmarCierre } from './confirmar-cierre';

async function montar(sinRespuesta = false) {
  const ctl = configurar();
  await conSesion(ctl, []);
  const sesion = TestBed.inject(SesionServicio);
  TestBed.inject(CapturaServicio).registrar(() => true);
  if (sinRespuesta) TestBed.inject(CapturaServicio).registrarEnvioSinRespuesta(() => true);
  const previo = document.createElement('button');
  document.body.appendChild(previo);
  previo.focus();
  sesion.solicitarCierre();
  const f = TestBed.createComponent(ConfirmarCierre);
  document.body.appendChild(f.nativeElement);
  await asentar(f);
  return { f, ctl, sesion, previo, el: f.nativeElement as HTMLElement };
}

describe('Confirmar cierre de sesión (IT-150; SPEC-CORE-001, DEC-088 a)', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('body > button, app-confirmar-cierre').forEach((e) => e.remove());
  });

  it('es un alertdialog modal, descrito, con el foco en «Seguir trabajando»', async () => {
    const { el } = await montar();
    const d = el.querySelector('[role="alertdialog"]')!;
    expect(d.getAttribute('aria-modal')).toBe('true');
    expect(el.querySelector(`#${d.getAttribute('aria-describedby')}`)?.textContent).toContain(
      'no se ha guardado',
    );
    expect(document.activeElement).toBe(boton(el, 'Seguir trabajando'));
  });

  it('IT-346: sin envíos pendientes no habla de cambios aplicados', async () => {
    const { el } = await montar();
    expect(el.textContent).not.toContain('pudo quedar aplicado');
  });

  it('IT-346: con un cambio sin respuesta dice que pudo quedar aplicado y que se revise antes de repetirlo', async () => {
    const { el } = await montar(true);
    const d = el.querySelector('[role="alertdialog"]')!;
    const texto = el.querySelector(`#${d.getAttribute('aria-describedby')}`)?.textContent;
    expect(texto).toContain('pudo quedar aplicado');
    expect(texto).toContain('revisa antes de repetirlo');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('«Seguir trabajando» cancela sin cerrar y al quitarse devuelve el foco', async () => {
    const { f, el, ctl, sesion, previo } = await montar();
    boton(el, 'Seguir trabajando')?.click();
    expect(sesion.cierrePendiente()).toBe(false);
    expect(sesion.estado()).not.toBe('sin-sesion');
    ctl.expectNone(`${API}/core/sesiones`);
    f.destroy();
    expect(document.activeElement).toBe(previo);
  });

  it('teclado: Escape cancela', async () => {
    const { ctl, sesion } = await montar();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(sesion.cierrePendiente()).toBe(false);
    expect(sesion.estado()).not.toBe('sin-sesion');
    ctl.expectNone(`${API}/core/sesiones`);
  });

  it('«Cerrar sesión y descartar» cierra y avisa al servidor', async () => {
    const { el, ctl, sesion } = await montar();
    boton(el, 'Cerrar sesión y descartar')?.click();
    expect(sesion.estado()).toBe('sin-sesion');
    const p = ctl.expectOne(`${API}/core/sesiones`);
    expect(p.request.method).toBe('DELETE');
    p.flush(null, { status: 204, statusText: 'x' });
  });

  it('si el control previo ya no existe, destruir no falla', async () => {
    const { f, previo } = await montar();
    previo.remove();
    expect(() => f.destroy()).not.toThrow();
  });

  it('axe', async () => {
    const { el } = await montar();
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
