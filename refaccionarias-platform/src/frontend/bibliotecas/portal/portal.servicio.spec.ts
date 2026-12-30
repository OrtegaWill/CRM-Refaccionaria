import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { interceptorDelPortal } from './portal.interceptor';
import {
  CODIGO_ACCESO_ESPERA,
  MENSAJE_SERVIDOR,
  MENSAJES_PORTAL,
  mensajeDeEspera,
} from './portal.mensajes';
import { PortalServicio } from './portal.servicio';
import { RELOJ_DEL_PORTAL, SesionDelPortal } from './sesion-del-portal';

const P = '/api/v1/portal';
const tic = () => new Promise((r) => setTimeout(r));

describe('Portal: servicio e interceptor de sesión (IT-616; SPEC-SYN-003 §8.2-§8.4)', () => {
  let ahora = 1_000_000;
  function montar() {
    ahora = 1_000_000;
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([interceptorDelPortal])),
        provideHttpClientTesting(),
        { provide: RELOJ_DEL_PORTAL, useValue: () => ahora },
      ],
    });
    return {
      portal: TestBed.inject(PortalServicio),
      sesion: TestBed.inject(SesionDelPortal),
      ctl: TestBed.inject(HttpTestingController),
      http: TestBed.inject(HttpClient),
    };
  }

  /** Entra y pasa el segundo factor con marcas propias. */
  async function entrarCompleto(c: ReturnType<typeof montar>) {
    const e = c.portal.entrar('ana@ejemplo.test', 'clave-ficticia-larga');
    c.ctl.expectOne(`${P}/sesiones`).flush({ marca: 'marca-uno', venceEn: '2026-12-14T20:00:00Z' });
    await e;
    const f = c.portal.segundoFactor({ codigo: '123456' });
    c.ctl
      .expectOne(`${P}/sesiones/segundo-factor`)
      .flush({ marca: 'marca-dos', venceEn: '2026-12-14T20:00:00Z' });
    await f;
  }

  it('entrar manda correo y contraseña sin marca; con credenciales; queda en «solo contraseña»', async () => {
    const c = montar();
    const e = c.portal.entrar('ana@ejemplo.test', 'clave-ficticia-larga');
    const req = c.ctl.expectOne(`${P}/sesiones`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      correo: 'ana@ejemplo.test',
      contrasena: 'clave-ficticia-larga',
    });
    expect(req.request.headers.has('X-Marca-Portal')).toBe(false);
    expect(req.request.withCredentials).toBe(true);
    req.flush({ marca: 'marca-uno', venceEn: '2026-12-14T20:00:00Z' });
    expect((await e).ok).toBe(true);
    expect(c.sesion.nivel()).toBe('contrasena');
  });

  it('mutación 1: toda escritura al portal lleva la marca vigente; las lecturas y otras rutas no', async () => {
    const c = montar();
    const e = c.portal.entrar('ana@ejemplo.test', 'clave-ficticia-larga');
    c.ctl.expectOne(`${P}/sesiones`).flush({ marca: 'marca-uno', venceEn: 'x' });
    await e;
    const f = c.portal.segundoFactor({ codigoRecuperacion: 'abcd-efgh' });
    const segundo = c.ctl.expectOne(`${P}/sesiones/segundo-factor`);
    expect(segundo.request.headers.get('X-Marca-Portal')).toBe('marca-uno');
    expect(segundo.request.body).toEqual({ codigoRecuperacion: 'abcd-efgh' });
    segundo.flush({ marca: 'marca-dos', venceEn: 'x' });
    await f;
    expect(c.sesion.nivel()).toBe('completa');

    const g = c.portal.codigosNuevos();
    const codigos = c.ctl.expectOne(`${P}/yo/codigos-recuperacion`);
    expect(codigos.request.headers.get('X-Marca-Portal')).toBe('marca-dos');
    codigos.flush({ codigos: ['c1', 'c2'] });
    expect(await g).toEqual({ ok: true, valor: ['c1', 'c2'] });

    const d = c.portal.cerrarSesion('9b1d0000-0000-0000-0000-000000000001');
    const cerrar = c.ctl.expectOne(`${P}/yo/sesiones/9b1d0000-0000-0000-0000-000000000001`);
    expect(cerrar.request.method).toBe('DELETE');
    expect(cerrar.request.headers.get('X-Marca-Portal')).toBe('marca-dos');
    cerrar.flush(null, { status: 204, statusText: 'No Content' });
    await d;

    const l = c.portal.misSesiones();
    const leer = c.ctl.expectOne(`${P}/yo/sesiones`);
    expect(leer.request.headers.has('X-Marca-Portal')).toBe(false);
    leer.flush({ elementos: [] });
    await l;

    for (const url of [
      '/api/v1/core/sesiones',
      '/api/v1/portalx',
      'https://otro.test/api/v1/portal/x',
    ]) {
      const o = firstValueFrom(c.http.post(url, {}));
      const r = c.ctl.expectOne(url);
      expect(r.request.headers.has('X-Marca-Portal')).toBe(false);
      expect(r.request.withCredentials).toBe(false);
      r.flush({});
      await o;
    }
  });

  it('salir manda DELETE con marca y olvida la sesión; la siguiente escritura ya no lleva marca', async () => {
    const c = montar();
    await entrarCompleto(c);
    const s = c.portal.salir();
    const req = c.ctl.expectOne(`${P}/sesiones/actual`);
    expect(req.request.method).toBe('DELETE');
    expect(req.request.headers.get('X-Marca-Portal')).toBe('marca-dos');
    req.flush(null, { status: 204, statusText: 'No Content' });
    expect((await s).ok).toBe(true);
    expect(c.sesion.nivel()).toBe('fuera');
    expect(c.sesion.marca()).toBeNull();
    const e = c.portal.entrar('ana@ejemplo.test', 'otra-clave-ficticia');
    const nueva = c.ctl.expectOne(`${P}/sesiones`);
    expect(nueva.request.headers.has('X-Marca-Portal')).toBe(false);
    nueva.flush({ marca: 'm', venceEn: 'x' });
    await e;
  });

  it('portal.sesion.requerida: la sesión se pierde y pide volver a entrar', async () => {
    const c = montar();
    await entrarCompleto(c);
    const l = c.portal.misSesiones();
    c.ctl
      .expectOne(`${P}/yo/sesiones`)
      .flush({ codigo: 'portal.sesion.requerida' }, { status: 401, statusText: 'x' });
    const r = await l;
    expect(r.ok).toBe(false);
    expect(c.sesion.nivel()).toBe('fuera');
    expect(c.sesion.motivo()).toBe('requerida');
    expect(c.sesion.redireccion()?.destino).toBe('entrar');
  });

  it('mutación 5: portal.sesion.confirmar no pierde la sesión y reintenta solo tras repetir el segundo factor', async () => {
    const c = montar();
    await entrarCompleto(c);
    const l = c.portal.misSesiones();
    c.ctl
      .expectOne(`${P}/yo/sesiones`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'x' });
    await tic();
    expect(c.sesion.nivel()).toBe('completa');
    expect(c.sesion.marca()).toBe('marca-dos');
    expect(c.sesion.confirmando()).toBe(true);
    c.ctl.expectNone(`${P}/yo/sesiones`);

    // Un código malo no reintenta.
    const malo = c.portal.segundoFactor({ codigo: '000000' });
    c.ctl
      .expectOne(`${P}/sesiones/segundo-factor`)
      .flush(
        { codigo: 'portal.segundo_factor.codigo_no_valido' },
        { status: 401, statusText: 'x' },
      );
    expect(await malo).toMatchObject({
      ok: false,
      error: { mensaje: 'El código no es válido o ya se usó.' },
    });
    await tic();
    c.ctl.expectNone(`${P}/yo/sesiones`);
    expect(c.sesion.confirmando()).toBe(true);

    const bueno = c.portal.segundoFactor({ codigo: '654321' });
    c.ctl.expectOne(`${P}/sesiones/segundo-factor`).flush({ marca: 'marca-tres', venceEn: 'x' });
    await bueno;
    await tic();
    const otra = c.ctl.expectOne(`${P}/yo/sesiones`);
    otra.flush({ elementos: [] });
    expect(await l).toEqual({ ok: true, valor: [] });
    expect(c.sesion.confirmando()).toBe(false);
  });

  it('mutación 5: si se cancela la confirmación, no se reintenta y la sesión sigue', async () => {
    const c = montar();
    await entrarCompleto(c);
    const g = c.portal.codigosNuevos();
    c.ctl
      .expectOne(`${P}/yo/codigos-recuperacion`)
      .flush({ codigo: 'portal.sesion.confirmar' }, { status: 403, statusText: 'x' });
    await tic();
    c.sesion.cancelarConfirmacion();
    const r = await g;
    expect(r).toMatchObject({ ok: false, error: { codigo: 'portal.sesion.confirmar' } });
    c.ctl.expectNone(`${P}/yo/codigos-recuperacion`);
    expect(c.sesion.nivel()).toBe('completa');
  });

  it('mutación 6: un 429 no deja reenviar antes de Retry-After', async () => {
    const c = montar();
    const e = c.portal.entrar('ana@ejemplo.test', 'clave-ficticia-larga');
    c.ctl
      .expectOne(`${P}/sesiones`)
      .flush(
        { codigo: 'portal.acceso.espera' },
        { status: 429, statusText: 'x', headers: { 'Retry-After': '30' } },
      );
    expect(await e).toMatchObject({
      ok: false,
      error: { mensaje: 'Demasiados intentos. Podrá intentar de nuevo en 30 s.' },
    });
    expect(c.sesion.enEspera()).toBe(true);
    ahora += 29_001;
    const otra = await c.portal.entrar('ana@ejemplo.test', 'clave-ficticia-larga');
    expect(otra).toMatchObject({ ok: false, error: { codigo: 'portal.acceso.espera' } });
    const factor = await c.portal.segundoFactor({ codigo: '123456' });
    expect(factor.ok).toBe(false);
    c.ctl.expectNone(() => true);
    ahora += 1_000;
    const ya = c.portal.entrar('ana@ejemplo.test', 'clave-ficticia-larga');
    c.ctl.expectOne(`${P}/sesiones`).flush({ marca: 'm', venceEn: 'x' });
    expect((await ya).ok).toBe(true);
  });

  it('aceptar invitación: cuerpo exacto; la política del servidor llega a cada campo sin copiar el mínimo', async () => {
    const c = montar();
    const a = c.portal.aceptarInvitacion('INV-FICTICIA', 'Ana Prueba', 'corta');
    const req = c.ctl.expectOne(`${P}/invitaciones/aceptar`);
    expect(req.request.body).toEqual({
      codigo: 'INV-FICTICIA',
      nombre: 'Ana Prueba',
      contrasena: 'corta',
    });
    req.flush(
      {
        codigo: 'portal.contrasena.no_cumple_politica',
        mensaje: 'texto del servidor',
        detalle: [
          { campo: 'nombre', mensaje: 'Obligatorio, 200 caracteres como máximo.' },
          { campo: 'contrasena', mensaje: 'largo' },
          { campo: 'contrasena', mensaje: 'comun' },
        ],
      },
      { status: 422, statusText: 'x' },
    );
    const r = await a;
    expect(r).toEqual({
      ok: false,
      error: {
        estado: 422,
        codigo: 'portal.contrasena.no_cumple_politica',
        mensaje: 'La contraseña o los datos no cumplen la política del portal.',
        campos: {
          nombre: 'Escriba su nombre (200 caracteres como máximo).',
          contrasena: 'La contraseña no tiene el largo que pide el portal.',
        },
      },
    });
  });

  it('sin red: mensaje propio, la sesión no cambia', async () => {
    const c = montar();
    await entrarCompleto(c);
    const l = c.portal.misSesiones();
    c.ctl.expectOne(`${P}/yo/sesiones`).error(new ProgressEvent('error'));
    expect(await l).toMatchObject({ ok: false, error: { estado: 0 } });
    expect(c.sesion.nivel()).toBe('completa');
  });

  describe('restaurar al arrancar (IT-645)', () => {
    it('recupera marca y nivel con una lectura sin marca; la marca recuperada va en la siguiente escritura', async () => {
      const c = montar();
      const r = c.portal.restaurar();
      const req = c.ctl.expectOne(`${P}/sesiones/actual`);
      expect(req.request.method).toBe('GET');
      expect(req.request.headers.has('X-Marca-Portal')).toBe(false);
      req.flush({ marca: 'marca-de-la-cookie', nivel: 'completa', venceEn: 'x' });
      await r;
      expect(c.sesion.nivel()).toBe('completa');
      const k = c.portal.codigosNuevos();
      const w = c.ctl.expectOne(`${P}/yo/codigos-recuperacion`);
      expect(w.request.headers.get('X-Marca-Portal')).toBe('marca-de-la-cookie');
      w.flush({ codigos: [] });
      await k;
    });

    it('mutación 7: sin sesión queda fuera sin motivo ni redirección', async () => {
      const c = montar();
      const r = c.portal.restaurar();
      c.ctl
        .expectOne(`${P}/sesiones/actual`)
        .flush({ codigo: 'portal.sesion.requerida' }, { status: 401, statusText: 'x' });
      await r;
      expect(c.sesion.nivel()).toBe('fuera');
      expect(c.sesion.motivo()).toBeNull();
      expect(c.sesion.redireccion()).toBeNull();
    });

    it('una respuesta sin nivel válido no abre la sesión', async () => {
      const c = montar();
      const r = c.portal.restaurar();
      c.ctl.expectOne(`${P}/sesiones/actual`).flush({ marca: 'm', nivel: 'fuera', venceEn: 'x' });
      await r;
      expect(c.sesion.nivel()).toBe('fuera');
      expect(c.sesion.marca()).toBeNull();
    });
  });
});

describe('Portal: textos en usted (IT-1281)', () => {
  it('los mensajes del portal hablan de usted', () => {
    expect(MENSAJES_PORTAL[CODIGO_ACCESO_ESPERA]).toBe(
      'Demasiados intentos. Espere antes de volver a intentar.',
    );
    expect(MENSAJE_SERVIDOR).toBe('El portal no pudo responder. Inténtelo de nuevo en un momento.');
    expect(mensajeDeEspera(30)).toBe('Demasiados intentos. Podrá intentar de nuevo en 30 s.');
  });
});
