import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';

const P = '/api/v1/portal';

/** Monta el portal con la sesión del nivel pedido y navega a `url`. */
async function montarPortal(url: string, nivel: 'contrasena' | 'completa' = 'completa') {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      provideRouter([{ path: 'portal', children: rutasDelPortal }]),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  if (nivel === 'completa') sesion.completo('marca-dos');
  const harness = await RouterTestingHarness.create(url);
  const ctl = TestBed.inject(HttpTestingController);
  const router = TestBed.inject(Router);
  const raiz = (): HTMLElement => harness.fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      harness.fixture.detectChanges();
    }
    await harness.fixture.whenStable();
  };
  await listo();
  const campo = (etiqueta: string) =>
    Array.from(raiz().querySelectorAll('ui-campo'))
      .find((c) => c.querySelector('label')?.textContent === etiqueta)!
      .querySelector('input') as HTMLInputElement;
  const escribir = (etiqueta: string, valor: string) => {
    const i = campo(etiqueta);
    i.value = valor;
    i.dispatchEvent(new Event('input'));
  };
  const enviar = async () => {
    raiz()
      .querySelector('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await listo();
  };
  const botones = (texto: string) =>
    Array.from(raiz().querySelectorAll('button')).filter((b) => b.textContent?.trim() === texto);
  const boton = (texto: string) => botones(texto)[0]!;
  const errores = () =>
    Array.from(raiz().querySelectorAll('ui-campo [role="alert"], ui-campo .error')).map((e) =>
      e.textContent?.trim(),
    );
  return {
    harness,
    ctl,
    sesion,
    router,
    raiz,
    listo,
    campo,
    escribir,
    enviar,
    boton,
    botones,
    errores,
  };
}

describe('Portal: invitar administrador (IT-644; SPEC-SYN-003 §6 y §7.1)', () => {
  it('cuerpo exacto; el código se muestra una vez y se olvida al salir y volver (mutación 3)', async () => {
    const m = await montarPortal('/portal/invitar');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.enviar();
    m.ctl.expectNone(`${P}/invitaciones`);
    expect(m.raiz().textContent).toContain('Escribe el correo de la persona que invitas.');
    m.escribir('Correo', 'admin@ejemplo.test');
    await m.enviar();
    const req = m.ctl.expectOne({ method: 'POST', url: `${P}/invitaciones` });
    expect(req.request.body).toEqual({ correo: 'admin@ejemplo.test' });
    expect(req.request.headers.get('X-Marca-Portal')).toBe('marca-dos');
    req.flush(
      { id: 'i-1', codigo: 'INVITA-FICTICIO-42', venceEn: '2026-12-15T16:00:00Z' },
      { status: 201, statusText: 'Created' },
    );
    await m.listo();
    expect(m.raiz().querySelector('[data-codigo]')?.textContent).toBe('INVITA-FICTICIO-42');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.harness.navigateByUrl('/portal/sesiones');
    m.ctl.expectOne(`${P}/yo/sesiones`).flush({ elementos: [] });
    await m.harness.navigateByUrl('/portal/invitar');
    await m.listo();
    expect(m.raiz().textContent).not.toContain('INVITA-FICTICIO-42');
    expect(m.campo('Correo').value).toBe('');
  });

  it('422 en su campo sin perder lo escrito; 403 con su texto; segundo factor cancelado', async () => {
    const m = await montarPortal('/portal/invitar');
    m.escribir('Correo', 'no-es-correo');
    await m.enviar();
    m.ctl.expectOne(`${P}/invitaciones`).flush(
      {
        codigo: 'core.datos_invalidos',
        mensaje: 'Datos no válidos.',
        detalle: [{ campo: 'correo', mensaje: 'Correo no válido.' }],
      },
      { status: 422, statusText: 'x' },
    );
    await m.listo();
    expect(m.raiz().textContent).toContain('Correo no válido.');
    expect(m.campo('Correo').value).toBe('no-es-correo');

    await m.enviar();
    m.ctl
      .expectOne(`${P}/invitaciones`)
      .flush({ codigo: 'core.permiso.denegado', mensaje: 'x' }, { status: 403, statusText: 'x' });
    await m.listo();
    expect(m.raiz().querySelector('[data-error-form]')?.textContent).toContain(
      'No tienes permiso para esta acción.',
    );

    await m.enviar();
    m.ctl
      .expectOne(`${P}/invitaciones`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'x' });
    await m.listo();
    m.boton('Cancelar').click();
    await m.listo();
    m.ctl.expectNone(`${P}/invitaciones`);
    expect(m.raiz().querySelector('[data-error-form]')?.textContent).toContain(
      'No se envió la invitación',
    );
    expect(m.raiz().querySelector('[data-codigo]')).toBeNull();
  });
});
