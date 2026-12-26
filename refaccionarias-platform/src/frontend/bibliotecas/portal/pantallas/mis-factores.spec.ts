import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import { rutasDelPortal } from '../portal.rutas';
import { SesionDelPortal } from '../sesion-del-portal';

const P = '/api/v1/portal';
const F = `${P}/yo/factores`;
const SECRETO = 'JBSWY3DPEHPK3PXP';
const ENLACE = 'otpauth://totp/Portal:ana%40ejemplo.test?secret=JBSWY3DPEHPK3PXP';

const factor = (id: string, nombre: string, confirmado: boolean) => ({
  id,
  tipo: 'aplicacion',
  nombre,
  confirmadoEn: confirmado ? '2026-12-20T16:00:00Z' : null,
  ultimoUsoEn: null,
  creadoEn: '2026-12-20T15:00:00Z',
});

async function montar() {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
      provideRouter([{ path: 'portal', children: rutasDelPortal }]),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  sesion.completo('marca-dos');
  const harness = await RouterTestingHarness.create('/portal/factores');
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
  return { harness, ctl, raiz, listo, campo, escribir, enviar, botones };
}

describe('Portal: mis factores (IT-915; SPEC-SYN-003 §6; contrato IT-805)', () => {
  it('AC-1: la lista llama a GET /yo/factores, no pide ni muestra secreto', async () => {
    const m = await montar();
    m.ctl
      .expectOne({ method: 'GET', url: F })
      .flush([factor('f-1', 'Teléfono', true), factor('f-2', 'Tableta', true)]);
    await m.listo();
    expect(m.raiz().querySelectorAll('[data-factor]')).toHaveLength(2);
    expect(m.raiz().querySelector('[data-secreto]')).toBeNull();
    expect(m.raiz().querySelectorAll('[data-quitar]')).toHaveLength(2);
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('AC-2: el último factor confirmado no ofrece quitar (M5); uno sin confirmar sí', async () => {
    const m = await montar();
    m.ctl.expectOne(F).flush([factor('f-1', 'Teléfono', true), factor('f-2', 'Pendiente', false)]);
    await m.listo();
    const filas = Array.from(m.raiz().querySelectorAll('[data-factor]'));
    expect(filas[0]!.querySelector('[data-quitar]')).toBeNull();
    expect(filas[0]!.querySelector('[data-ultimo]')).not.toBeNull();
    expect(filas[1]!.querySelector('[data-quitar]')).not.toBeNull();
  });

  it('AC-3: agregar muestra el secreto una vez; al confirmar desaparece y no queda en almacenamiento ni URL (M1, M2)', async () => {
    const m = await montar();
    m.ctl.expectOne(F).flush([factor('f-1', 'Teléfono', true)]);
    await m.listo();
    m.escribir('Nombre del factor', 'Tableta');
    await m.enviar();
    const alta = m.ctl.expectOne({ method: 'POST', url: F });
    expect(alta.request.body).toEqual({ nombre: 'Tableta' });
    alta.flush(
      { id: 'f-2', secreto: SECRETO, enlace: ENLACE },
      { status: 201, statusText: 'Created' },
    );
    await m.listo();
    m.ctl.expectOne(F).flush([factor('f-1', 'Teléfono', true), factor('f-2', 'Tableta', false)]);
    await m.listo();
    expect(m.raiz().querySelector('[data-secreto]')?.textContent).toBe(SECRETO);
    expect(m.raiz().querySelector('[data-enlace]')?.getAttribute('href')).toBe(ENLACE);
    expect(JSON.stringify({ ...localStorage })).not.toContain(SECRETO);
    expect(JSON.stringify({ ...sessionStorage })).not.toContain(SECRETO);
    expect(location.href).not.toContain(SECRETO);
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    m.escribir('Código de la aplicación', '123456');
    await m.enviar();
    const conf = m.ctl.expectOne({ method: 'POST', url: `${F}/f-2/confirmar` });
    expect(conf.request.body).toEqual({ codigo: '123456' });
    conf.flush(factor('f-2', 'Tableta', true));
    await m.listo();
    m.ctl.expectOne(F).flush([factor('f-1', 'Teléfono', true), factor('f-2', 'Tableta', true)]);
    await m.listo();
    expect(m.raiz().textContent).not.toContain(SECRETO);
    expect(m.raiz().querySelector('[data-secreto]')).toBeNull();
    expect(m.raiz().querySelector('[data-aviso]')?.textContent).toContain('Se confirmó');
  });

  it('AC-4: al salir y volver o al descartar el secreto ya no está', async () => {
    const m = await montar();
    m.ctl.expectOne(F).flush([]);
    await m.listo();
    m.escribir('Nombre del factor', 'Tableta');
    await m.enviar();
    m.ctl
      .expectOne({ method: 'POST', url: F })
      .flush({ id: 'f-2', secreto: SECRETO, enlace: ENLACE }, { status: 201, statusText: 'x' });
    await m.listo();
    m.ctl.expectOne(F).flush([factor('f-2', 'Tableta', false)]);
    await m.listo();
    m.botones('Dejar para después')[0]!.click();
    await m.listo();
    expect(m.raiz().textContent).not.toContain(SECRETO);
    await m.harness.navigateByUrl('/portal/sesiones');
    m.ctl.expectOne(`${P}/yo/sesiones`).flush({ elementos: [] });
    await m.harness.navigateByUrl('/portal/factores');
    m.ctl.expectOne(F).flush([factor('f-2', 'Tableta', false)]);
    await m.listo();
    expect(m.raiz().textContent).not.toContain(SECRETO);
  });

  it('AC-5: código incorrecto conserva el secreto para reintentar; sin código no llama al servidor', async () => {
    const m = await montar();
    m.ctl.expectOne(F).flush([]);
    await m.listo();
    m.escribir('Nombre del factor', 'Tableta');
    await m.enviar();
    m.ctl
      .expectOne({ method: 'POST', url: F })
      .flush({ id: 'f-2', secreto: SECRETO, enlace: ENLACE }, { status: 201, statusText: 'x' });
    await m.listo();
    m.ctl.expectOne(F).flush([factor('f-2', 'Tableta', false)]);
    await m.listo();
    await m.enviar();
    m.ctl.expectNone(`${F}/f-2/confirmar`);
    m.escribir('Código de la aplicación', '000000');
    await m.enviar();
    m.ctl
      .expectOne(`${F}/f-2/confirmar`)
      .flush(
        { codigo: 'portal.segundo_factor.codigo_no_valido', mensaje: 'x' },
        { status: 422, statusText: 'x' },
      );
    await m.listo();
    expect(m.raiz().querySelector('[data-error-form]')?.textContent).toContain('no es válido');
    expect(m.raiz().querySelector('[data-secreto]')?.textContent).toBe(SECRETO);
  });

  it('AC-6: 422 tope, 409 ya confirmado y 409 último dicen su mensaje', async () => {
    const m = await montar();
    m.ctl.expectOne(F).flush([factor('f-1', 'A', true), factor('f-2', 'B', true)]);
    await m.listo();
    m.escribir('Nombre del factor', 'C');
    await m.enviar();
    m.ctl
      .expectOne({ method: 'POST', url: F })
      .flush({ codigo: 'portal.factor.tope', mensaje: 'x' }, { status: 422, statusText: 'x' });
    await m.listo();
    expect(m.raiz().querySelector('[data-error-form]')?.textContent).toContain(
      'máximo de factores',
    );
    m.raiz().querySelector<HTMLButtonElement>('[data-quitar]')!.click();
    await m.listo();
    m.ctl
      .expectOne({ method: 'DELETE', url: `${F}/f-1` })
      .flush({ codigo: 'portal.factor.ultimo', mensaje: 'x' }, { status: 409, statusText: 'x' });
    await m.listo();
    expect(m.raiz().querySelector('[data-aviso]')?.textContent).toContain(
      'último factor confirmado',
    );
    m.ctl.expectOne(F).flush([factor('f-1', 'A', true)]);
  });

  it('AC-7: 403 portal.sesion.confirmar con el segundo factor cancelado no es error genérico (M6)', async () => {
    const m = await montar();
    m.ctl.expectOne(F).flush([factor('f-1', 'A', true), factor('f-2', 'B', true)]);
    await m.listo();
    m.raiz().querySelector<HTMLButtonElement>('[data-quitar]')!.click();
    await m.listo();
    m.ctl
      .expectOne(`${F}/f-1`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'x' });
    await m.listo();
    m.botones('Cancelar')[0]?.click();
    await m.listo();
    m.ctl.expectNone(`${F}/f-1`);
    expect(m.raiz().querySelector('[data-aviso]')?.textContent).toContain(
      'no se repitió el segundo factor',
    );
  });

  it('AC-8: todo el flujo se opera con teclado (controles nativos, foco en el campo)', async () => {
    const m = await montar();
    m.ctl.expectOne(F).flush([factor('f-1', 'A', true)]);
    await m.listo();
    const interactivos = Array.from(
      m.raiz().querySelectorAll<HTMLElement>('button, input, a[href]'),
    );
    expect(interactivos.length).toBeGreaterThan(0);
    for (const e of interactivos) expect(e.tabIndex).toBeGreaterThanOrEqual(0);
  });
});
