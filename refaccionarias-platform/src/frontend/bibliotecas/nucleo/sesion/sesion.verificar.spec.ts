import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO, Entorno } from '../configuracion/entorno';
import {
  MENSAJE_CREDENCIALES,
  MENSAJE_CUENTA_BLOQUEADA,
  mensajeIntentosRestantes,
} from './mensajes';
import { interceptorSesion } from './sesion.interceptor';
import { SesionServicio } from './sesion.servicio';

const API = '/api/v1';
const TERMINAL = 'token-de-prueba-de-terminal-0000000000';

function inicio(n = 1) {
  return {
    sesionId: 's1',
    usuarioId: 'u1',
    sucursalId: 'suc1',
    debeCambiarContrasena: false,
    tokens: {
      tipoToken: 'Bearer',
      tokenAcceso: `acceso-${n}`,
      accesoVenceEn: new Date(Date.now() + 15 * 60_000).toISOString(),
      tokenRenovacion: `renovacion-${n}`,
      renovacionVenceEn: new Date(Date.now() + 12 * 3_600_000).toISOString(),
    },
  };
}

/** Sesión abierta y bloqueada, con la bandera `verificarParaDesbloquear` como se pida. */
async function bloqueada(bandera: boolean) {
  const entorno: Entorno = {
    urlApi: API,
    tokenTerminal: TERMINAL,
    banderas: { verificarParaDesbloquear: bandera },
  };
  TestBed.configureTestingModule({
    providers: [
      { provide: ENTORNO, useValue: entorno },
      provideHttpClient(withInterceptors([interceptorSesion])),
      provideHttpClientTesting(),
    ],
  });
  const sesion = TestBed.inject(SesionServicio);
  const ctl = TestBed.inject(HttpTestingController);
  TestBed.inject(HttpClient);
  const p = sesion.iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(inicio(1));
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
  sesion.bloquear();
  return { sesion, ctl };
}

describe('Desbloqueo con intentos restantes (IT-016, criterio 6; IT-015, POST /core/sesiones/verificar)', () => {
  afterEach(() => TestBed.inject(SesionServicio).cerrarLocal('usuario'));

  describe('con la bandera encendida', () => {
    it('IT-016 criterio 6: 204 desbloquea sin abrir sesión nueva: mismo token, una sola petición a /verificar', async () => {
      const { sesion, ctl } = await bloqueada(true);
      const p = sesion.desbloquear('secreta-123');
      const q = ctl.expectOne(`${API}/core/sesiones/verificar`);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toEqual({ contrasena: 'secreta-123' });
      expect(q.request.headers.get('Authorization')).toBe('Bearer acceso-1');
      q.flush(null, { status: 204, statusText: 'No Content' });
      expect((await p).correcto).toBe(true);
      expect(sesion.estado()).toBe('activa');
      expect(sesion.tokenDeAcceso()).toBe('acceso-1');
      ctl.expectNone(`${API}/core/sesiones`);
      ctl.expectNone((r) => r.method === 'DELETE');
    });

    it.each([4, 3, 1])(
      'IT-016 criterio 6: con 401 muestra exactamente %i intentos restantes y sigue bloqueada',
      async (n) => {
        const { sesion, ctl } = await bloqueada(true);
        const p = sesion.desbloquear('mala');
        ctl.expectOne(`${API}/core/sesiones/verificar`).flush(
          {
            tipo: 'autenticacion',
            codigo: 'core.sesion.credenciales_o_acceso_no_validos',
            intentosRestantes: n,
          },
          { status: 401, statusText: 'Unauthorized' },
        );
        const r = await p;
        expect(r.correcto).toBe(false);
        if (r.correcto) return;
        expect(r.intentosRestantes).toBe(n);
        expect(r.fallo).toBe('credenciales');
        expect(r.mensaje).toBe(mensajeIntentosRestantes(n));
        expect(r.mensaje).toContain(n === 1 ? 'Te queda 1 intento' : `Te quedan ${n} intentos`);
        expect(sesion.estado()).toBe('bloqueada');
      },
    );

    it('un 401 de verificar no renueva ni reintenta: contaría dos intentos', async () => {
      const { sesion, ctl } = await bloqueada(true);
      const p = sesion.desbloquear('mala');
      ctl
        .expectOne(`${API}/core/sesiones/verificar`)
        .flush({ intentosRestantes: 2 }, { status: 401, statusText: 'Unauthorized' });
      await p;
      ctl.expectNone(`${API}/core/sesiones/renovar`);
      ctl.expectNone(`${API}/core/sesiones/verificar`);
    });

    it('con 0 intentos: la cuenta queda bloqueada y el mensaje dice que avise al administrador', async () => {
      const { sesion, ctl } = await bloqueada(true);
      const p = sesion.desbloquear('mala');
      ctl
        .expectOne(`${API}/core/sesiones/verificar`)
        .flush({ intentosRestantes: 0 }, { status: 401, statusText: 'Unauthorized' });
      const r = await p;
      expect(r.correcto).toBe(false);
      if (r.correcto) return;
      expect(r.fallo).toBe('cuenta-bloqueada');
      expect(r.intentosRestantes).toBe(0);
      expect(r.mensaje).toBe(MENSAJE_CUENTA_BLOQUEADA);
      expect(r.mensaje).toMatch(/administrador/);
      expect(sesion.estado()).toBe('bloqueada');
    });

    it('un 401 sin intentosRestantes es un token que ya no vale: pasa a reautenticación y no inventa un conteo', async () => {
      const { sesion, ctl } = await bloqueada(true);
      const p = sesion.desbloquear('x');
      ctl
        .expectOne(`${API}/core/sesiones/verificar`)
        .flush({ codigo: 'core.sesion.no_valida' }, { status: 401, statusText: 'Unauthorized' });
      const r = await p;
      expect(r.correcto).toBe(false);
      if (!r.correcto) expect(r.intentosRestantes).toBeUndefined();
      expect(sesion.estado()).toBe('reautenticacion');
    });

    it('sin red: lo dice y sigue bloqueada', async () => {
      const { sesion, ctl } = await bloqueada(true);
      const p = sesion.desbloquear('x');
      ctl.expectOne(`${API}/core/sesiones/verificar`).error(new ProgressEvent('error'));
      const r = await p;
      expect(r.correcto === false && r.fallo).toBe('sin-red');
      expect(sesion.estado()).toBe('bloqueada');
    });
  });

  describe('con la bandera apagada (comportamiento de siempre)', () => {
    it('abre una sesión nueva con POST /core/sesiones y nunca llama a /verificar', async () => {
      const { sesion, ctl } = await bloqueada(false);
      const p = sesion.desbloquear('secreta-123');
      ctl.expectNone(`${API}/core/sesiones/verificar`);
      ctl.expectOne(`${API}/core/sesiones`).flush(inicio(2));
      expect((await p).correcto).toBe(true);
      ctl.expectOne((q) => q.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
      expect(sesion.tokenDeAcceso()).toBe('acceso-2');
    });

    it('con contraseña mala dice el mensaje uniforme, sin intentos restantes', async () => {
      const { sesion, ctl } = await bloqueada(false);
      const p = sesion.desbloquear('mala');
      ctl
        .expectOne(`${API}/core/sesiones`)
        .flush({ intentosRestantes: 3 }, { status: 401, statusText: 'x' });
      const r = await p;
      expect(r.correcto === false && r.mensaje).toBe(MENSAJE_CREDENCIALES);
      expect(r.correcto === false && r.intentosRestantes).toBeUndefined();
    });
  });
});

describe('Menores heredados de IT-014 (aviso del revisor)', () => {
  afterEach(() => TestBed.inject(SesionServicio).cerrarLocal('usuario'));

  it('cambiarContrasena respeta la época: un 204 tardío tras cerrar y entrar con otro usuario no apaga la bandera de ese otro', async () => {
    const { sesion, ctl } = await bloqueada(false);
    // La sesión sigue activa para el cambio de contraseña.
    const ya = sesion as unknown as { _estado: { set(v: string): void } };
    ya._estado.set('activa');
    const cambio = sesion.cambiarContrasena('actual1', 'nueva2');
    const peticion = ctl.expectOne(`${API}/core/sesiones/contrasena`);
    sesion.cerrarLocal('usuario');
    const otra = sesion.iniciar('beto', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush({ ...inicio(2), debeCambiarContrasena: true });
    await otra;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
    expect(sesion.debeCambiarContrasena()).toBe(true);
    peticion.flush(null, { status: 204, statusText: 'No Content' });
    await cambio;
    expect(sesion.debeCambiarContrasena()).toBe(true);
  });

  it('el 403 debe_cambiar_contrasena con la pantalla bloqueada se recuerda y se muestra al volver a activa', async () => {
    const { sesion, ctl } = await bloqueada(true);
    sesion.exigirCambioDeContrasena();
    expect(sesion.debeCambiarContrasena()).toBe(false);
    const p = sesion.desbloquear('secreta-123');
    ctl
      .expectOne(`${API}/core/sesiones/verificar`)
      .flush(null, { status: 204, statusText: 'No Content' });
    await p;
    expect(sesion.estado()).toBe('activa');
    expect(sesion.debeCambiarContrasena()).toBe(true);
  });

  it('el 403 debe_cambiar_contrasena en reautenticación se recuerda aunque la nueva sesión no lo traiga', async () => {
    const { sesion, ctl } = await bloqueada(false);
    sesion.vencer();
    expect(sesion.estado()).toBe('reautenticacion');
    sesion.exigirCambioDeContrasena();
    const p = sesion.reautenticar('secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(inicio(2));
    await p;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
    expect(sesion.debeCambiarContrasena()).toBe(true);
  });

  it('lo recordado no sobrevive al cierre de sesión', async () => {
    const { sesion, ctl } = await bloqueada(false);
    sesion.exigirCambioDeContrasena();
    sesion.cerrarLocal('usuario');
    const p = sesion.iniciar('beto', 'x');
    ctl.expectOne(`${API}/core/sesiones`).flush(inicio(3));
    await p;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
    expect(sesion.debeCambiarContrasena()).toBe(false);
  });
});
