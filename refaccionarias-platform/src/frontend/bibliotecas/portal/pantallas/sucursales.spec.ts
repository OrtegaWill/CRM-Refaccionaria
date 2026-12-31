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

const sucursal = (id: string, nombre: string, version: number) => ({
  id,
  empresaId: 'e-1',
  codigo: `C-${id}`,
  nombre,
  estado: 'activa',
  version,
  zonaHoraria: null,
  zonaEfectiva: 'America/Mexico_City',
});
const empresas = {
  elementos: [
    {
      id: 'e-1',
      organizacionId: 'o-1',
      razonSocial: 'Alfa Ficticia',
      identificadorFiscal: 'XAXX010101000',
      moneda: 'MXN',
      zonaHoraria: 'America/Mexico_City',
      preciosConImpuesto: false,
      activo: true,
      version: 1,
    },
  ],
};

async function abrirConLista(nombres = ['Centro']) {
  const m = await montarPortal('/portal/sucursales');
  m.ctl.expectOne(`${P}/empresas`).flush(empresas);
  m.ctl
    .expectOne(`${P}/sucursales`)
    .flush({ elementos: nombres.map((n, i) => sucursal(`s-${i + 1}`, n, 2)) });
  await m.listo();
  return m;
}
const etiqueta = (m: Awaited<ReturnType<typeof montarPortal>>, texto: string) =>
  m.raiz().querySelector<HTMLButtonElement>(`button[aria-label="${texto}"]`)!;

describe('Portal: sucursales y enlace (IT-644; SPEC-SYN-003 §6 y §7.1)', () => {
  it('lista, filtro por empresa, crear con cuerpo exacto y editar con versión; axe', async () => {
    const m = await abrirConLista();
    expect(m.raiz().querySelectorAll('[data-sucursal]')).toHaveLength(1);
    expect(m.raiz().textContent).toContain('Alfa Ficticia');
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    const filtro = m.raiz().querySelector<HTMLSelectElement>('#portal-filtro-empresa')!;
    filtro.value = 'e-1';
    filtro.dispatchEvent(new Event('change'));
    await m.listo();
    m.ctl.expectOne(`${P}/sucursales?empresaId=e-1`).flush({ elementos: [] });
    await m.listo();
    expect(m.raiz().textContent).toContain('No hay sucursales a su alcance');

    m.boton('Nueva sucursal').click();
    await m.listo();
    expect(m.raiz().querySelector<HTMLSelectElement>('#portal-empresa-sucursal')!.value).toBe(
      'e-1',
    );
    m.escribir('Código', 'S09');
    m.escribir('Nombre', 'Sur');
    await m.enviar();
    const alta = m.ctl.expectOne({ method: 'POST', url: `${P}/sucursales` });
    expect(alta.request.body).toEqual({
      empresaId: 'e-1',
      codigo: 'S09',
      nombre: 'Sur',
      zonaHoraria: null,
    });
    alta.flush(sucursal('s-9', 'Sur', 1), { status: 201, statusText: 'Created' });
    await m.listo();
    m.ctl
      .expectOne(`${P}/sucursales?empresaId=e-1`)
      .flush({ elementos: [sucursal('s-9', 'Sur', 1)] });
    await m.listo();

    etiqueta(m, 'Editar Sur').click();
    await m.listo();
    m.escribir('Nombre', 'Sur Dos');
    m.escribir('Zona horaria (vacía: la de la empresa)', 'America/Monterrey');
    await m.enviar();
    const put = m.ctl.expectOne({ method: 'PUT', url: `${P}/sucursales/s-9` });
    expect(put.request.body).toEqual({
      nombre: 'Sur Dos',
      zonaHoraria: 'America/Monterrey',
      version: 1,
    });
    put.flush({ codigo: 'core.version_obsoleta', mensaje: 'x' }, { status: 409, statusText: 'x' });
    await m.listo();
    m.ctl
      .expectOne(`${P}/sucursales?empresaId=e-1`)
      .flush({ elementos: [sucursal('s-9', 'Sur', 6)] });
    await m.listo();
    expect(m.campo('Nombre').value).toBe('Sur Dos');
    await m.enviar();
    expect(
      m.ctl.expectOne({ method: 'PUT', url: `${P}/sucursales/s-9` }).request.body.version,
    ).toBe(6);
  });

  it('mutación 3: el código de enlace se muestra una vez y se olvida al salir y volver', async () => {
    const m = await abrirConLista();
    etiqueta(m, 'Código de sucursal nueva para Centro').click();
    await m.listo();
    const req = m.ctl.expectOne(`${P}/sucursales/s-1/codigo-enlace`);
    expect(req.request.body).toEqual({ modo: 'nueva' });
    req.flush({
      enlaceId: 'l-1',
      codigo: 'CODIGO-FICTICIO-77',
      modo: 'nueva',
      venceEn: '2026-12-14T16:00:00Z',
    });
    await m.listo();
    expect(m.raiz().querySelector('[data-codigo]')?.textContent).toBe('CODIGO-FICTICIO-77');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    expect(m.router.url).not.toContain('CODIGO-FICTICIO-77');

    await m.harness.navigateByUrl('/portal/empresas');
    m.ctl.expectOne(`${P}/empresas`).flush({ elementos: [] });
    await m.harness.navigateByUrl('/portal/sucursales');
    m.ctl.expectOne(`${P}/empresas`).flush(empresas);
    m.ctl.expectOne(`${P}/sucursales`).flush({ elementos: [sucursal('s-1', 'Centro', 2)] });
    await m.listo();
    expect(m.raiz().textContent).not.toContain('CODIGO-FICTICIO-77');
    expect(m.raiz().querySelector('[data-codigo]')).toBeNull();
  });

  it('mutación 4: revocar no se envía sin confirmar en pantalla; «No revocar» no envía nada', async () => {
    const m = await abrirConLista();
    const revocar = etiqueta(m, 'Revocar el enlace de Centro');
    revocar.focus();
    revocar.click();
    await m.listo();
    m.ctl.expectNone(`${P}/sucursales/s-1/revocar-enlace`);
    expect(m.raiz().querySelector('[data-confirmar-revocar]')).not.toBeNull();
    expect(m.raiz().ownerDocument.activeElement?.textContent?.trim()).toBe('No revocar');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    m.boton('No revocar').click();
    await m.listo();
    m.ctl.expectNone(`${P}/sucursales/s-1/revocar-enlace`);
    expect(m.raiz().ownerDocument.activeElement).toBe(revocar);

    revocar.click();
    await m.listo();
    m.boton('Sí, revocar').click();
    await m.listo();
    m.ctl
      .expectOne(`${P}/sucursales/s-1/revocar-enlace`)
      .flush({ enlaceId: 'l-1', sucursalId: 's-1', estado: 'revocado', version: 3 });
    await m.listo();
    expect(m.raiz().querySelector('[data-aviso-enlace]')?.textContent).toContain(
      'Se revocó el enlace de Centro.',
    );
  });

  it('mutación 5: cancelar el segundo factor no reintenta ni da por revocado', async () => {
    const m = await abrirConLista();
    etiqueta(m, 'Revocar el enlace de Centro').click();
    await m.listo();
    m.boton('Sí, revocar').click();
    await m.listo();
    m.ctl
      .expectOne(`${P}/sucursales/s-1/revocar-enlace`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'Forbidden' });
    await m.listo();
    expect(m.raiz().querySelector('[data-confirmacion]')).not.toBeNull();
    m.boton('Cancelar').click();
    await m.listo();
    m.ctl.expectNone(`${P}/sucursales/s-1/revocar-enlace`);
    const aviso = m.raiz().querySelector('[data-aviso-enlace]')?.textContent ?? '';
    expect(aviso).toContain('No se revocó el enlace: no se repitió el segundo factor.');
    expect(aviso).not.toContain('Se revocó');
    m.ctl.verify();
  });

  it('suspender muestra el error del servidor (D2) y un 403 de la lista no es lista vacía', async () => {
    const m = await abrirConLista();
    etiqueta(m, 'Suspender el enlace de Centro').click();
    await m.listo();
    m.ctl
      .expectOne(`${P}/sucursales/s-1/suspender-enlace`)
      .flush({ codigo: 'core.no_existe', mensaje: 'x' }, { status: 404, statusText: 'Not Found' });
    await m.listo();
    expect(m.raiz().querySelector('[data-aviso-enlace]')?.textContent).toContain(
      'Ya no existe o no está a su alcance.',
    );

    TestBed.resetTestingModule();
    const n = await montarPortal('/portal/sucursales');
    n.ctl.expectOne(`${P}/empresas`).flush({ elementos: [] });
    n.ctl
      .expectOne(`${P}/sucursales`)
      .flush({ codigo: 'core.permiso.denegado', mensaje: 'x' }, { status: 403, statusText: 'x' });
    await n.listo();
    expect(n.raiz().textContent).toContain('No tiene permiso para ver esta lista.');
    expect(n.raiz().textContent).not.toContain('No hay sucursales');
  });

  for (const pendiente of [true, false])
    it(`AC-727c-17: con lineaBasePendiente en ${pendiente}, lo que se ofrece en la sucursal y en su empresa`, async () => {
      const m = await montarPortal('/portal/sucursales');
      m.ctl.expectOne(`${P}/empresas`).flush({
        elementos: [{ ...empresas.elementos[0], lineaBasePendiente: pendiente }],
      });
      m.ctl.expectOne(`${P}/sucursales`).flush({
        elementos: [{ ...sucursal('s-1', 'Centro', 2), lineaBasePendiente: pendiente }],
      });
      await m.listo();

      expect(!!m.raiz().querySelector('[data-solo-lectura]')).toBe(pendiente);
      expect(!etiqueta(m, 'Editar Centro')).toBe(pendiente);
      expect(!etiqueta(m, 'Código de sucursal nueva para Centro')).toBe(pendiente);
      expect(!m.boton('Nueva sucursal')).toBe(pendiente);
      expect(etiqueta(m, 'Código para adoptar Centro')).not.toBeNull();
      expect(m.raiz().textContent?.includes('Solo lectura')).toBe(pendiente);
      expect(await violacionesAxe(m.raiz())).toEqual([]);

      etiqueta(m, 'Código para adoptar Centro').click();
      await m.listo();
      expect(m.ctl.expectOne(`${P}/sucursales/s-1/codigo-enlace`).request.body).toEqual({
        modo: 'adoptar',
      });
    });

  it('AC-727c-17: la empresa pendiente no se ofrece en el alta; otra empresa sí admite sucursales', async () => {
    const m = await montarPortal('/portal/sucursales');
    const otra = { ...empresas.elementos[0], id: 'e-2', razonSocial: 'Beta Ficticia' };
    m.ctl.expectOne(`${P}/empresas`).flush({
      elementos: [{ ...empresas.elementos[0], lineaBasePendiente: true }, otra],
    });
    m.ctl.expectOne(`${P}/sucursales`).flush({ elementos: [] });
    await m.listo();

    m.boton('Nueva sucursal').click();
    await m.listo();
    const opciones = m.raiz().querySelectorAll('#portal-empresa-sucursal option');
    expect(Array.from(opciones, (o) => (o as HTMLOptionElement).value)).toEqual(['', 'e-2']);

    const filtro = m.raiz().querySelector<HTMLSelectElement>('#portal-filtro-empresa')!;
    filtro.value = 'e-1';
    filtro.dispatchEvent(new Event('change'));
    await m.listo();
    m.ctl.expectOne(`${P}/sucursales?empresaId=e-1`).flush({ elementos: [] });
    await m.listo();
    expect(m.boton('Nueva sucursal')).toBeUndefined();
  });

  it('AC-727c-11: un 409 de línea base pendiente dice qué hacer', async () => {
    const m = await abrirConLista();
    etiqueta(m, 'Código de sucursal nueva para Centro').click();
    await m.listo();
    m.ctl
      .expectOne(`${P}/sucursales/s-1/codigo-enlace`)
      .flush(
        { codigo: 'core.adopcion.linea_base_pendiente', mensaje: 'x' },
        { status: 409, statusText: 'Conflict' },
      );
    await m.listo();
    expect(m.raiz().querySelector('[data-aviso-enlace]')?.textContent).toContain(
      'Envíe la línea base desde la sucursal',
    );
  });
});
