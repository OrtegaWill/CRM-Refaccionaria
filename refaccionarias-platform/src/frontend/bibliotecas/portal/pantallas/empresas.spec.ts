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

const empresa = (id: string, razonSocial: string, version: number) => ({
  id,
  organizacionId: 'o-1',
  razonSocial,
  identificadorFiscal: 'XAXX010101000',
  moneda: 'MXN',
  zonaHoraria: 'America/Mexico_City',
  preciosConImpuesto: false,
  activo: true,
  version,
});

describe('Portal: empresas (IT-644; SPEC-SYN-003 §6 y §7.1)', () => {
  it('lista, crear con cuerpo exacto, 422 en su campo sin perder lo escrito; axe', async () => {
    const m = await montarPortal('/portal/empresas');
    expect(m.raiz().querySelector('ui-esqueleto')).not.toBeNull();
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [empresa('e-1', 'Alfa Ficticia', 1)] });
    await m.listo();
    expect(m.raiz().querySelectorAll('[data-empresa]')).toHaveLength(1);
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    m.boton('Nueva empresa').click();
    await m.listo();
    await m.enviar();
    m.ctl.expectNone(`${P}/empresas`);
    m.escribir('Razón social', 'Beta Ficticia');
    m.escribir('Identificador fiscal', 'XEXX010101000');
    m.escribir('Moneda', 'pesos');
    m.escribir('Zona horaria', 'America/Mexico_City');
    (m.raiz().querySelector('input[type="checkbox"]') as HTMLInputElement).click();
    await m.enviar();
    const req = m.ctl.expectOne({ method: 'POST', url: `${P}/empresas` });
    expect(req.request.body).toEqual({
      razonSocial: 'Beta Ficticia',
      identificadorFiscal: 'XEXX010101000',
      moneda: 'pesos',
      zonaHoraria: 'America/Mexico_City',
      preciosConImpuesto: true,
    });
    req.flush(
      {
        codigo: 'core.datos_invalidos',
        mensaje: 'Datos no válidos.',
        detalle: [{ campo: 'moneda', mensaje: 'Moneda de tres letras, del servidor.' }],
      },
      { status: 422, statusText: 'x' },
    );
    await m.listo();
    expect(m.raiz().querySelector('[data-error-form]')?.textContent).toContain('Datos no válidos.');
    expect(m.raiz().textContent).toContain('Moneda de tres letras, del servidor.');
    expect(m.campo('Razón social').value).toBe('Beta Ficticia');
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    m.escribir('Moneda', 'MXN');
    await m.enviar();
    m.ctl
      .expectOne({ method: 'POST', url: `${P}/empresas` })
      .flush(empresa('e-2', 'Beta Ficticia', 1), { status: 201, statusText: 'Created' });
    await m.listo();
    expect(m.raiz().querySelector('form')).toBeNull();
    m.ctl.expectOne(`${P}/empresas`).flush({
      elementos: [empresa('e-1', 'Alfa Ficticia', 1), empresa('e-2', 'Beta Ficticia', 1)],
    });
    await m.listo();
    expect(m.raiz().querySelectorAll('[data-empresa]')).toHaveLength(2);
  });

  it('mutación 2: editar manda la versión; el 409 relee, conserva lo escrito y usa la versión nueva', async () => {
    const m = await montarPortal('/portal/empresas');
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [empresa('e-1', 'Alfa Ficticia', 4)] });
    await m.listo();
    m.boton('Editar').click();
    await m.listo();
    expect(m.campo('Razón social').value).toBe('Alfa Ficticia');
    m.escribir('Razón social', 'Alfa Renombrada');
    await m.enviar();
    const put = m.ctl.expectOne({ method: 'PUT', url: `${P}/empresas/e-1` });
    expect(put.request.body).toEqual({
      razonSocial: 'Alfa Renombrada',
      identificadorFiscal: 'XAXX010101000',
      moneda: 'MXN',
      zonaHoraria: 'America/Mexico_City',
      preciosConImpuesto: false,
      version: 4,
    });
    put.flush({ codigo: 'core.version_obsoleta', mensaje: 'x' }, { status: 409, statusText: 'x' });
    await m.listo();
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [empresa('e-1', 'Alfa de Otro', 5)] });
    await m.listo();
    expect(m.campo('Razón social').value).toBe('Alfa Renombrada');
    expect(m.raiz().querySelector('[data-error-form]')?.textContent).toContain(
      'Otra persona cambió esto',
    );
    await m.enviar();
    const otra = m.ctl.expectOne({ method: 'PUT', url: `${P}/empresas/e-1` });
    expect(otra.request.body.version).toBe(5);
    expect(otra.request.body.razonSocial).toBe('Alfa Renombrada');
  });

  it('mutación 6: un 403 se muestra como falta de permiso, no como lista vacía', async () => {
    const m = await montarPortal('/portal/empresas');
    m.ctl
      .expectOne(`${P}/empresas`)
      .flush(
        { codigo: 'core.permiso.denegado', mensaje: 'x' },
        { status: 403, statusText: 'Forbidden' },
      );
    await m.listo();
    expect(m.raiz().textContent).toContain('No tiene permiso para ver esta lista.');
    expect(m.raiz().textContent).not.toContain('No hay empresas');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('mutación 1: con solo la contraseña ninguna pantalla nueva se abre', async () => {
    for (const ruta of ['empresas', 'sucursales', 'invitar']) {
      TestBed.resetTestingModule();
      const m = await montarPortal(`/portal/${ruta}`, 'contrasena');
      expect(m.router.url).toBe('/portal/segundo-factor');
      m.ctl.expectNone(`${P}/empresas`);
      m.ctl.expectNone(`${P}/sucursales`);
    }
  });

  it('teclado: Escape cancela y el foco vuelve al botón; menú con las pantallas nuevas', async () => {
    const m = await montarPortal('/portal/empresas');
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [] });
    await m.listo();
    const enlaces = Array.from(m.raiz().querySelectorAll('nav a')).map((a) =>
      a.textContent?.trim(),
    );
    expect(enlaces).toEqual(
      expect.arrayContaining(['Empresas', 'Sucursales', 'Invitar administrador']),
    );
    const nueva = m.boton('Nueva empresa');
    nueva.focus();
    nueva.click();
    await m.listo();
    expect(m.raiz().ownerDocument.activeElement).toBe(m.campo('Razón social'));
    m.raiz()
      .querySelector('form')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await m.listo();
    expect(m.raiz().querySelector('form')).toBeNull();
    expect(m.raiz().ownerDocument.activeElement?.textContent?.trim()).toBe('Nueva empresa');
  });

  for (const pendiente of [true, false])
    it(`AC-727c-17: con lineaBasePendiente en ${pendiente}, la empresa ${pendiente ? 'es de solo lectura' : 'se edita'}`, async () => {
      const m = await montarPortal('/portal/empresas');
      m.ctl.expectOne(`${P}/empresas`).flush({
        elementos: [{ ...empresa('e-1', 'Alfa Ficticia', 1), lineaBasePendiente: pendiente }],
      });
      await m.listo();
      expect(!!m.raiz().querySelector('[data-solo-lectura]')).toBe(pendiente);
      expect(!m.boton('Editar')).toBe(pendiente);
      expect(m.raiz().textContent?.includes('Precios con impuesto: No')).toBe(pendiente);
      expect(m.boton('Nueva empresa')).toBeDefined();
      expect(await violacionesAxe(m.raiz())).toEqual([]);
    });
});
