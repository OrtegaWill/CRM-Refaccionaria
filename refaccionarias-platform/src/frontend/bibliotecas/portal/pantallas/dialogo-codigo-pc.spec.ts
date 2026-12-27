import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { RELOJ_DEL_PORTAL, SesionDelPortal } from '../sesion-del-portal';
import { DialogoCodigoPc, type AvisoDeCodigoPc } from './dialogo-codigo-pc';

const P = '/api/v1/portal';
const OTRO = `${P}/pcs/pc-ficticia-3/codigo`;
const INICIO = Date.parse('2026-12-15T16:00:00Z');
const PC = { dispositivoId: 'pc-ficticia-3', nombre: 'Mostrador dos', sucursalId: 'suc-1' };

@Component({
  imports: [DialogoCodigoPc],
  template: `
    <button type="button" id="origen">Generar otro código</button>
    <app-portal-dialogo-codigo-pc (cerrado)="avisos.push($event)" />
  `,
})
class Anfitrion {
  readonly dialogo = viewChild.required(DialogoCodigoPc);
  readonly avisos: AvisoDeCodigoPc[] = [];
}

async function montar() {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      { provide: RELOJ_DEL_PORTAL, useValue: () => INICIO },
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  sesion.completo('marca-dos');
  const fixture = TestBed.createComponent(Anfitrion);
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      fixture.detectChanges();
    }
    await fixture.whenStable();
  };
  await listo();
  const q = <T extends HTMLElement = HTMLElement>(s: string) => raiz().querySelector<T>(s);
  const origen = q('#origen')!;
  return { fixture, ctl, sesion, raiz, listo, q, origen, host: fixture.componentInstance };
}

const emitido = {
  dispositivoId: 'pc-ficticia-3',
  codigo: 'OTRO-FICTICIO-3141',
  venceEn: '2026-12-15T16:15:00Z',
  orden: {
    id: 'o-2',
    sucursalId: 'suc-1',
    tipo: 'altaPc',
    estado: 'pendiente',
    venceEn: '2026-12-15T16:15:00Z',
  },
};

describe('Portal: diálogo del código de PC y «Generar otro código» (IT-697)', () => {
  it('otro código: se muestra, el foco queda dentro (Tab) y al cerrar vuelve; sin decir «PC creada»', async () => {
    const m = await montar();
    m.origen.focus();
    const p = m.host.dialogo().generarOtro(PC, m.origen);
    const req = m.ctl.expectOne({ method: 'POST', url: OTRO });
    expect(req.request.body).toEqual({});
    expect(req.request.headers.has('Idempotency-Key')).toBe(false);
    req.flush(emitido, { status: 202, statusText: 'Accepted' });
    expect(await p).toBeNull();
    await m.listo();
    m.ctl
      .expectOne(`${P}/sucursales/estado`)
      .flush({ elementos: [{ sucursalId: 'suc-1', estado: 'atrasada' }] });
    await m.listo();
    expect(m.q('[data-codigo]')?.textContent?.trim()).toBe('OTRO-FICTICIO-3141');
    expect(m.q('[data-estado-sucursal]')?.textContent).toContain('Atrasada');
    expect(m.q('[data-cuenta]')?.textContent).toContain('15:00');
    expect(document.activeElement).toBe(m.q('[data-cerrar]'));
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    // Mientras está abierto no se genera otro encima.
    expect(await m.host.dialogo().generarOtro(PC, m.origen)).toBeNull();
    m.ctl.expectNone(OTRO);

    m.q('[data-dialogo-codigo]')!.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Tab', bubbles: true, cancelable: true }),
    );
    expect(document.activeElement).toBe(m.q('[data-cerrar]'));

    m.q('[data-cerrar]')!.click();
    await m.listo();
    expect(m.q('[data-codigo]')).toBeNull();
    expect(m.host.dialogo().abierto()).toBe(false);
    expect(document.activeElement).toBe(m.origen);
    expect(m.host.avisos.length).toBe(1);
    expect(m.host.avisos[0]!.texto).toContain('queda por crear');
    expect(m.host.avisos[0]!.texto).not.toMatch(/creada/i);
  });

  it('SPEC-SYN-001 §5: el aviso al cerrar depende del estado de la PC; «queda por crear» solo si está pendiente', async () => {
    const m = await montar();
    m.origen.focus();
    m.host.dialogo().mostrar(emitido, { ...PC, estado: 'activa' }, m.origen);
    await m.listo();
    m.q('[data-cerrar]')!.click();
    await m.listo();
    expect(m.host.avisos[0]!.texto).toBe(`Se generó el código de la PC ${PC.nombre}.`);
    expect(m.host.avisos[0]!.texto).not.toContain('queda por crear');

    m.host.dialogo().mostrar(emitido, { ...PC, estado: 'revocada' }, m.origen);
    await m.listo();
    m.q('[data-cerrar]')!.click();
    await m.listo();
    expect(m.host.avisos[1]!.texto).not.toContain('queda por crear');

    m.host.dialogo().mostrar(emitido, { ...PC, estado: 'pendiente' }, m.origen);
    await m.listo();
    m.q('[data-cerrar]')!.click();
    await m.listo();
    expect(m.host.avisos[2]!.texto).toContain('queda por crear');
  });

  it('otro código con el segundo factor cancelado, 409 o red: su aviso y sin código', async () => {
    const m = await montar();
    let p = m.host.dialogo().generarOtro(PC, m.origen);
    m.ctl
      .expectOne(OTRO)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'x' });
    await m.listo();
    m.sesion.cancelarConfirmacion();
    expect(await p).toEqual({
      tono: 'peligro',
      texto: 'No se generó el código: no se repitió el segundo factor.',
    });

    p = m.host.dialogo().generarOtro(PC, m.origen);
    m.ctl
      .expectOne(OTRO)
      .flush(
        { codigo: 'syn.dispositivo.transicion_invalida', mensaje: 'x' },
        { status: 409, statusText: 'x' },
      );
    expect((await p)?.texto).toBe('La PC ya no está en un estado que permita generar un código.');

    p = m.host.dialogo().generarOtro(PC, m.origen);
    m.ctl.expectOne(OTRO).flush({ mensaje: 'x' }, { status: 503, statusText: 'x' });
    expect((await p)?.texto).toContain('No se confirmó si se hizo.');
    await m.listo();
    expect(m.q('[data-codigo]')).toBeNull();
  });

  it('M8 (IT-697): Escape deja la señal de la vista en null, no solo el DOM; al reabrir no vuelve el código (mutación 8)', async () => {
    const m = await montar();
    m.origen.focus();
    const p = m.host.dialogo().generarOtro(PC, m.origen);
    m.ctl.expectOne(OTRO).flush(emitido, { status: 202, statusText: 'Accepted' });
    await p;
    await m.listo();
    m.ctl.expectOne(`${P}/sucursales/estado`).flush({ elementos: [] });
    await m.listo();
    expect(m.host.dialogo()['vista']()).not.toBeNull();
    m.q('[data-dialogo-codigo]')!.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }),
    );
    await m.listo();
    expect(m.host.dialogo()['vista']()).toBeNull();
    expect(m.host.dialogo().abierto()).toBe(false);
    expect(m.raiz().textContent).not.toContain('OTRO-FICTICIO-3141');
    expect(m.host.avisos.length).toBe(1);
    await m.listo();
    m.ctl.expectNone(OTRO);
    // Al volver a abrir, un código solo llega por una petición nueva.
    const otra = m.host.dialogo().generarOtro(PC, m.origen);
    m.ctl
      .expectOne(OTRO)
      .flush({ ...emitido, codigo: 'OTRO-FICTICIO-4271' }, { status: 202, statusText: 'Accepted' });
    await otra;
    await m.listo();
    m.ctl.expectOne(`${P}/sucursales/estado`).flush({ elementos: [] });
    await m.listo();
    expect(m.q('[data-codigo]')?.textContent?.trim()).toBe('OTRO-FICTICIO-4271');
  });
});
