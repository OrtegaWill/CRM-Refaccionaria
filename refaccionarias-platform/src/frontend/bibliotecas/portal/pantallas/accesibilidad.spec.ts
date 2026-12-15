import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';

const P = '/api/v1/portal';

async function montar(url: string, nivel: 'sin' | 'contrasena' | 'completa') {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      provideRouter([{ path: 'portal', children: rutasDelPortal }]),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  if (nivel !== 'sin') sesion.entro('marca-uno');
  if (nivel === 'completa') sesion.completo('marca-dos');
  const harness = await RouterTestingHarness.create(url);
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => harness.fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      harness.fixture.detectChanges();
    }
    await harness.fixture.whenStable();
  };
  await listo();
  const enviar = async () => {
    raiz()
      .querySelector('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await listo();
  };
  const etiquetaDelActivo = () => {
    const a = document.activeElement as HTMLElement | null;
    return a?.id ? raiz().querySelector(`label[for="${a.id}"]`)?.textContent?.trim() : null;
  };
  return { harness, ctl, raiz, listo, enviar, etiquetaDelActivo };
}

describe('Portal: accesibilidad, foco al primer error y nombres (IT-669)', () => {
  it('entrar: el foco va al primer campo con error', async () => {
    const m = await montar('/portal/entrar', 'sin');
    await m.enviar();
    expect(m.etiquetaDelActivo()).toBe('Correo');
  });

  it('invitar: el foco va al correo con error', async () => {
    const m = await montar('/portal/invitar', 'completa');
    await m.enviar();
    expect(m.etiquetaDelActivo()).toBe('Correo');
  });

  it('aceptar invitación: el foco va al primer campo con error', async () => {
    const m = await montar('/portal/invitacion', 'sin');
    await m.enviar();
    expect(m.etiquetaDelActivo()).toBe('Código de invitación');
  });

  it('segundo factor: el foco regresa al código con error', async () => {
    const m = await montar('/portal/segundo-factor', 'contrasena');
    (m.raiz().querySelector('button[type="button"]') as HTMLElement).focus();
    await m.enviar();
    expect(m.etiquetaDelActivo()).toBe('Código de la aplicación');
  });

  it('sucursales: lista con nombre; el foco va a la empresa sin elegir; botones con nombre', async () => {
    const m = await montar('/portal/sucursales', 'completa');
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [] });
    m.ctl.match(() => true).forEach((r) => r.flush({ elementos: [] }));
    await m.listo();
    const nueva = Array.from(m.raiz().querySelectorAll('button')).find(
      (b) => b.textContent?.trim() === 'Nueva sucursal',
    )!;
    nueva.click();
    await m.listo();
    await m.enviar();
    expect(m.etiquetaDelActivo()).toBe('Empresa de la sucursal');
    for (const b of Array.from(m.raiz().querySelectorAll('button'))) {
      expect((b.textContent ?? '').trim() || b.getAttribute('aria-label')).toBeTruthy();
    }
  });
});
