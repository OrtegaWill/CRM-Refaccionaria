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
const SECRETO = 'AAAAAAAAAAAAAAAA';
const ENLACE = 'otpauth://totp/Portal:ana%40ejemplo.test?secret=AAAAAAAAAAAAAAAA';

describe('Portal: pantallas de acceso (IT-616; SPEC-SYN-003 §8.2, §8.3 y §11)', () => {
  async function montar(url = '/portal/entrar') {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([interceptorDelPortal])),
        provideHttpClientTesting(),
        provideRouter([{ path: 'portal', children: rutasDelPortal }]),
      ],
    });
    const harness = await RouterTestingHarness.create(url);
    const ctl = TestBed.inject(HttpTestingController);
    const sesion = TestBed.inject(SesionDelPortal);
    const router = TestBed.inject(Router);
    const el = () =>
      harness.routeNativeElement!.closest('app-portal-marco') ?? harness.fixture.nativeElement;
    const raiz = (): HTMLElement => harness.fixture.nativeElement;
    const listo = async () => {
      for (let i = 0; i < 3; i++) {
        await new Promise((r) => setTimeout(r));
        harness.fixture.detectChanges();
      }
      await harness.fixture.whenStable();
    };
    const campo = (etiqueta: string) =>
      Array.from(raiz().querySelectorAll('ui-campo'))
        .find((c) => c.querySelector('label')?.textContent === etiqueta)!
        .querySelector('input') as HTMLInputElement;
    const escribir = (etiqueta: string, valor: string) => {
      const i = campo(etiqueta);
      i.value = valor;
      i.dispatchEvent(new Event('input'));
    };
    const enviar = async (form?: Element | null) => {
      (form ?? raiz().querySelector('form'))!.dispatchEvent(
        new Event('submit', { cancelable: true }),
      );
      await listo();
    };
    const boton = (texto: string) =>
      Array.from(raiz().querySelectorAll('button')).find((b) => b.textContent?.trim() === texto)!;
    return { harness, ctl, sesion, router, el, raiz, listo, campo, escribir, enviar, boton };
  }
  // Otro archivo del mismo proceso pudo dejar vivo el latido de la pestaña (`pestana.viva.*`, cada 5 s, en
  // `diario-de-envios`): escribe en localStorage a media prueba y la cuenta deja de ser de lo que hace el portal.
  // Se apaga como al cerrar la pestaña; las comprobaciones de «nada en el navegador» siguen exigiendo cero.
  beforeEach(() => window.dispatchEvent(new Event('pagehide')));

  type Montaje = Awaited<ReturnType<typeof montar>>;

  async function entrarCompleto(m: Montaje) {
    m.escribir('Correo', 'ana@ejemplo.test');
    m.escribir('Contraseña', 'clave-ficticia-larga');
    await m.enviar();
    m.ctl.expectOne(`${P}/sesiones`).flush({ marca: 'marca-uno', venceEn: 'x' });
    await m.listo();
    expect(m.router.url).toBe('/portal/segundo-factor');
    m.escribir('Código de la aplicación', '123456');
    await m.enviar();
    m.ctl.expectOne(`${P}/sesiones/segundo-factor`).flush({ marca: 'marca-dos', venceEn: 'x' });
    await m.listo();
    expect(m.router.url).toBe('/portal/sesiones');
  }

  const sesionDeEjemplo = (id: string, actual: boolean) => ({
    id,
    creadoEn: '2026-12-14T15:00:00Z',
    ultimoUsoEn: '2026-12-14T16:00:00Z',
    venceEn: '2026-12-14T23:00:00Z',
    direccion: '192.0.2.10',
    navegador: actual ? 'Navegador A' : 'Navegador B',
    actual,
  });

  it('entrar, segundo factor y mis sesiones; sin datos no llama; axe sin violaciones', async () => {
    const m = await montar();
    expect(m.raiz().querySelector('h1')?.textContent).toBe('Entrar al portal');
    expect(m.campo('Contraseña').type).toBe('password');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.enviar();
    m.ctl.expectNone(`${P}/sesiones`);
    expect(Array.from(m.raiz().querySelectorAll('.error')).map((e) => e.textContent)).toEqual([
      'Escribe tu correo.',
      'Escribe tu contraseña.',
    ]);

    m.escribir('Correo', 'ana@ejemplo.test');
    m.escribir('Contraseña', 'clave-ficticia-larga');
    await m.enviar();
    m.ctl.expectOne(`${P}/sesiones`).flush({ marca: 'marca-uno', venceEn: 'x' });
    await m.listo();
    expect(m.router.url).toBe('/portal/segundo-factor');
    expect(m.raiz().ownerDocument.activeElement).toBe(m.campo('Código de la aplicación'));
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    // Con solo la contraseña no hay menú de sesión completa.
    expect(m.raiz().querySelector('nav')).toBeNull();

    m.boton('Usar un código de recuperación').click();
    await m.listo();
    m.escribir('Código de recuperación', 'abcd-efgh');
    await m.enviar();
    const req = m.ctl.expectOne(`${P}/sesiones/segundo-factor`);
    expect(req.request.body).toEqual({ codigoRecuperacion: 'abcd-efgh' });
    req.flush({ marca: 'marca-dos', venceEn: 'x' });
    await m.listo();
    expect(m.router.url).toBe('/portal/sesiones');
    m.ctl
      .expectOne(`${P}/yo/sesiones`)
      .flush({ elementos: [sesionDeEjemplo('s-1', true), sesionDeEjemplo('s-2', false)] });
    await m.listo();
    expect(m.raiz().querySelectorAll('[data-sesion]')).toHaveLength(2);
    expect(m.raiz().querySelector('ui-insignia')?.textContent).toContain('Esta sesión');
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    // Cerrar otra sesión relee la lista.
    m.boton('Cerrar').click();
    await m.listo();
    const cerrar = m.ctl.expectOne(`${P}/yo/sesiones/s-2`);
    expect(cerrar.request.headers.get('X-Marca-Portal')).toBe('marca-dos');
    cerrar.flush(null, { status: 204, statusText: 'No Content' });
    await m.listo();
    m.ctl.expectOne(`${P}/yo/sesiones`).flush({ elementos: [sesionDeEjemplo('s-1', true)] });
    await m.listo();
    expect(m.raiz().querySelectorAll('[data-sesion]')).toHaveLength(1);
  });

  it('contraseña rechazada: mensaje uniforme y la contraseña no se conserva', async () => {
    const m = await montar();
    m.escribir('Correo', 'nadie@ejemplo.test');
    m.escribir('Contraseña', 'clave-ficticia-larga');
    await m.enviar();
    m.ctl
      .expectOne(`${P}/sesiones`)
      .flush({ codigo: 'portal.acceso.no_valido' }, { status: 401, statusText: 'x' });
    await m.listo();
    expect(m.raiz().querySelector('ui-aviso')?.textContent).toContain(
      'Correo o contraseña no válidos.',
    );
    expect(m.campo('Contraseña').value).toBe('');
    expect(m.router.url).toBe('/portal/entrar');
  });

  it('mutación 3: con solo la contraseña no se abre ninguna pantalla de sesión completa', async () => {
    const m = await montar();
    await m.harness.navigateByUrl('/portal/sesiones');
    expect(m.router.url).toBe('/portal/entrar');
    m.sesion.entro('marca-uno');
    for (const url of ['/portal/sesiones', '/portal/codigos']) {
      await m.harness.navigateByUrl(url);
      expect(m.router.url).toBe('/portal/segundo-factor');
    }
    m.ctl.expectNone(`${P}/yo/sesiones`);
  });

  it('mutaciones 2 y 4: el secreto se muestra una vez, no queda en el navegador ni en la dirección', async () => {
    const m = await montar('/portal/invitacion');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    m.escribir('Código de invitación', 'INV-FICTICIA');
    m.escribir('Nombre', 'Ana Prueba');
    m.escribir('Contraseña', 'clave-ficticia-larga');
    await m.enviar();
    const req = m.ctl.expectOne(`${P}/invitaciones/aceptar`);
    expect(req.request.body).toEqual({
      codigo: 'INV-FICTICIA',
      nombre: 'Ana Prueba',
      contrasena: 'clave-ficticia-larga',
    });
    req.flush(
      { usuarioId: 'u-1', correo: 'ana@ejemplo.test', secreto: SECRETO, enlace: ENLACE },
      { status: 201, statusText: 'Created' },
    );
    await m.listo();
    expect(m.raiz().querySelector('[data-secreto]')?.textContent).toBe(SECRETO);
    expect(m.raiz().querySelector('[data-enlace]')?.getAttribute('href')).toBe(ENLACE);
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    const enNavegador = [
      m.router.url,
      location.href,
      document.cookie,
      ...Object.values({ ...localStorage }),
      ...Object.values({ ...sessionStorage }),
    ].join(' ');
    for (const s of [SECRETO, 'INV-FICTICIA', 'clave-ficticia-larga'])
      expect(enNavegador).not.toContain(s);
    expect(localStorage.length + sessionStorage.length).toBe(0);

    await m.harness.navigateByUrl('/portal/entrar');
    await m.harness.navigateByUrl('/portal/invitacion');
    expect(m.raiz().textContent).not.toContain(SECRETO);
    expect(m.raiz().querySelector('[data-secreto]')).toBeNull();
  });

  it('aceptar: el error de política va a su campo, sin copiar el mínimo', async () => {
    const m = await montar('/portal/invitacion');
    m.escribir('Código de invitación', 'INV-FICTICIA');
    m.escribir('Nombre', 'Ana Prueba');
    m.escribir('Contraseña', 'corta');
    await m.enviar();
    m.ctl.expectOne(`${P}/invitaciones/aceptar`).flush(
      {
        codigo: 'portal.contrasena.no_cumple_politica',
        mensaje: 'x',
        detalle: [{ campo: 'contrasena', mensaje: 'largo' }],
      },
      { status: 422, statusText: 'x' },
    );
    await m.listo();
    const errores = Array.from(m.raiz().querySelectorAll('.error')).map((e) => e.textContent);
    expect(errores).toEqual(['La contraseña no tiene el largo que pide el portal.']);
    expect(m.campo('Contraseña').value).toBe('');
  });

  it('mutaciones 2 y 4: los códigos de recuperación se ven una vez y se olvidan al salir de la pantalla', async () => {
    const m = await montar();
    await entrarCompleto(m);
    m.ctl.expectOne(`${P}/yo/sesiones`).flush({ elementos: [] });
    await m.harness.navigateByUrl('/portal/codigos');
    await m.listo();
    m.boton('Generar códigos nuevos').click();
    await m.listo();
    m.ctl
      .expectOne(`${P}/yo/codigos-recuperacion`)
      .flush({ codigos: ['rc-ficticio-1', 'rc-ficticio-2'] });
    await m.listo();
    expect(m.raiz().querySelectorAll('[data-codigos] li')).toHaveLength(2);
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    expect(localStorage.length + sessionStorage.length).toBe(0);
    expect(m.router.url).not.toContain('rc-ficticio');

    await m.harness.navigateByUrl('/portal/sesiones');
    m.ctl.expectOne(`${P}/yo/sesiones`).flush({ elementos: [] });
    await m.harness.navigateByUrl('/portal/codigos');
    await m.listo();
    expect(m.raiz().textContent).not.toContain('rc-ficticio-1');
  });

  it('mutación 5: confirmar abre la repetición del segundo factor; Escape cancela sin perder la sesión', async () => {
    const m = await montar();
    await entrarCompleto(m);
    m.ctl
      .expectOne(`${P}/yo/sesiones`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'x' });
    await m.listo();
    const dialogo = m.raiz().querySelector('[data-confirmacion]')!;
    expect(dialogo).not.toBeNull();
    expect(m.raiz().querySelector('main')?.hasAttribute('inert')).toBe(true);
    expect(m.raiz().ownerDocument.activeElement).toBe(dialogo.querySelector('input'));
    expect(await violacionesAxe(m.raiz())).toEqual([]);

    dialogo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await m.listo();
    expect(m.raiz().querySelector('[data-confirmacion]')).toBeNull();
    expect(m.sesion.nivel()).toBe('completa');
    expect(m.router.url).toBe('/portal/sesiones');
    expect(m.raiz().textContent).toContain('Esta acción pide repetir tu segundo factor.');
    m.ctl.expectNone(`${P}/yo/sesiones`);

    // Reintentar: ahora sí confirma y la lectura se repite con la marca nueva.
    m.boton('Reintentar').click();
    await m.listo();
    m.ctl
      .expectOne(`${P}/yo/sesiones`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'x' });
    await m.listo();
    m.escribir('Código de la aplicación', '654321');
    await m.enviar(m.raiz().querySelector('[data-confirmacion] form'));
    m.ctl.expectOne(`${P}/sesiones/segundo-factor`).flush({ marca: 'marca-tres', venceEn: 'x' });
    await m.listo();
    m.ctl.expectOne(`${P}/yo/sesiones`).flush({ elementos: [sesionDeEjemplo('s-1', true)] });
    await m.listo();
    expect(m.raiz().querySelector('[data-confirmacion]')).toBeNull();
    expect(m.raiz().querySelectorAll('[data-sesion]')).toHaveLength(1);
  });

  it('sesión perdida en el servidor: vuelve a entrar con el aviso; salir regresa a entrar', async () => {
    const m = await montar();
    await entrarCompleto(m);
    m.ctl
      .expectOne(`${P}/yo/sesiones`)
      .flush({ codigo: 'portal.sesion.requerida' }, { status: 401, statusText: 'x' });
    await m.listo();
    expect(m.router.url).toBe('/portal/entrar');
    expect(m.raiz().textContent).toContain('Tu sesión del portal terminó. Vuelve a entrar.');

    await entrarCompleto(m);
    m.ctl.expectOne(`${P}/yo/sesiones`).flush({ elementos: [] });
    await m.listo();
    m.boton('Salir').click();
    await m.listo();
    m.ctl.expectOne(`${P}/sesiones/actual`).flush(null, { status: 204, statusText: 'No Content' });
    await m.listo();
    expect(m.router.url).toBe('/portal/entrar');
    expect(m.sesion.nivel()).toBe('fuera');
  });

  it('mutación 6: durante Retry-After el botón de entrar queda deshabilitado', async () => {
    const m = await montar();
    m.escribir('Correo', 'ana@ejemplo.test');
    m.escribir('Contraseña', 'clave-ficticia-larga');
    await m.enviar();
    m.ctl
      .expectOne(`${P}/sesiones`)
      .flush(
        { codigo: 'portal.acceso.espera' },
        { status: 429, statusText: 'x', headers: { 'Retry-After': '60' } },
      );
    await m.listo();
    expect(m.raiz().textContent).toContain('Podrás intentar de nuevo en 60 s.');
    expect(m.boton('Entrar').disabled).toBe(true);
  });
});
