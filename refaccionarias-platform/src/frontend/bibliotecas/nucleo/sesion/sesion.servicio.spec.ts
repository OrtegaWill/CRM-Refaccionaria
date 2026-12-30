import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NotificacionServicio } from '@ui';
import { CapturaServicio } from '../captura/captura.servicio';
import { ConexionServicio } from '../conexion/conexion.servicio';
import { ENTORNO, Entorno } from '../configuracion/entorno';
import {
  MENSAJE_ACCESO_NO_DISPONIBLE,
  MENSAJE_BLOQUEO_TEMPORAL,
  MENSAJE_CONTRASENA_ACTUAL,
  MENSAJE_CONTRASENA_NUEVA,
  MENSAJE_CREDENCIALES,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_PERMISO,
  MENSAJE_TERMINAL,
} from './mensajes';
import { interceptorSesion } from './sesion.interceptor';
import {
  ESPERA_MINIMA_VENCIMIENTO_SIN_FECHA_MS,
  INTERVALO_MINIMO_RENOVACION_MS,
  MARGEN_RENOVACION_MS,
  REINTENTO_RENOVACION_MS,
  SesionServicio,
} from './sesion.servicio';

const API = '/api/v1';
const TERMINAL = 'token-de-prueba-de-terminal-0000000000';
const VIDA_ACCESO_MS = 15 * 60_000;

function tokens(n: number, vidaMs = VIDA_ACCESO_MS) {
  return {
    tipoToken: 'Bearer',
    tokenAcceso: `acceso-${n}`,
    accesoVenceEn: new Date(Date.now() + vidaMs).toISOString(),
    tokenRenovacion: `renovacion-${n}`,
    renovacionVenceEn: new Date(Date.now() + 12 * 3_600_000).toISOString(),
  };
}

function inicio(n = 1) {
  return {
    sesionId: 's1',
    usuarioId: 'u1',
    sucursalId: 'suc1',
    debeCambiarContrasena: false,
    tokens: tokens(n),
  };
}

function preparar(entorno: Partial<Entorno> = {}) {
  TestBed.configureTestingModule({
    providers: [
      {
        provide: ENTORNO,
        useValue: { urlApi: API, tokenTerminal: TERMINAL, ...entorno },
      },
      provideHttpClient(withInterceptors([interceptorSesion])),
      provideHttpClientTesting(),
    ],
  });
  return {
    sesion: TestBed.inject(SesionServicio),
    http: TestBed.inject(HttpClient),
    ctl: TestBed.inject(HttpTestingController),
  };
}

/** Deja correr las promesas pendientes (los temporizadores falsos no las avanzan solos). */
const microtareas = () => vi.advanceTimersByTimeAsync(0);

async function iniciada(n = 1) {
  const c = preparar();
  const p = c.sesion.iniciar('ana', 'secreta-123');
  c.ctl.expectOne(`${API}/core/sesiones`).flush(inicio(n));
  await p;
  c.ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
  return c;
}

describe('SesionServicio (IT-012)', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    localStorage.clear();
    sessionStorage.clear();
  });
  afterEach(() => {
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    vi.useRealTimers();
    localStorage.clear();
    sessionStorage.clear();
  });

  describe('criterio 2: tokens solo en memoria', () => {
    it('iniciar, renovar y cerrar no escriben nada en localStorage, sessionStorage ni cookies', async () => {
      const { sesion, ctl } = await iniciada();
      await vi.advanceTimersByTimeAsync(VIDA_ACCESO_MS - MARGEN_RENOVACION_MS);
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokens(2));
      await microtareas();
      const guardado =
        JSON.stringify({ ...localStorage }) +
        JSON.stringify({ ...sessionStorage }) +
        document.cookie;
      expect(localStorage.length).toBe(0);
      expect(sessionStorage.length).toBe(0);
      expect(guardado).not.toMatch(/acceso-|renovacion-|token/i);
      const cierre = sesion.cerrar();
      ctl
        .expectOne((r) => r.method === 'DELETE')
        .flush(null, { status: 204, statusText: 'No Content' });
      await cierre;
      expect(localStorage.length + sessionStorage.length).toBe(0);
    });

    it('lo que el servicio expone no contiene tokens', async () => {
      const { sesion } = await iniciada();
      const publico = JSON.stringify({
        estado: sesion.estado(),
        usuario: sesion.usuario(),
        motivo: sesion.motivoCierre(),
        conAcceso: sesion.conAcceso(),
      });
      expect(publico).not.toMatch(/acceso-|renovacion-/);
    });
  });

  describe('criterio 3: mensajes de inicio de sesión', () => {
    it('el texto es el del servidor (ErroresCore): «Credenciales o acceso no válidos.» (m2)', () => {
      preparar();
      expect(MENSAJE_CREDENCIALES).toBe('Credenciales o acceso no válidos.');
    });
    it('IT-1282: los avisos de sesión hablan de usted', () => {
      preparar();
      expect(MENSAJE_TERMINAL).toContain('Pida al administrador que la autorice.');
      expect(MENSAJE_SERVIDOR).toContain('Inténtelo de nuevo; si sigue, avise al administrador.');
      expect(MENSAJE_BLOQUEO_TEMPORAL).toBe(
        'Su cuenta está bloqueada de forma temporal. Inténtelo más tarde.',
      );
      expect(MENSAJE_ACCESO_NO_DISPONIBLE).toContain('Revise su contraseña');
    });

    const causas = [
      {
        codigo: 'core.sesion.credenciales_o_acceso_no_validos',
        mensaje: 'Credenciales o acceso no válidos.',
      },
      { codigo: 'otro', mensaje: 'La cuenta no existe' },
      { codigo: 'bloqueada', mensaje: 'Cuenta bloqueada hasta las 10:00' },
      { codigo: undefined, mensaje: undefined },
    ];
    for (const causa of causas) {
      it(`un 401 (${causa.codigo ?? 'sin cuerpo'}) muestra siempre el mismo mensaje`, async () => {
        const { sesion, ctl } = preparar();
        const p = sesion.iniciar('quien-sea', 'x');
        ctl
          .expectOne(`${API}/core/sesiones`)
          .flush({ tipo: 'autenticacion', ...causa }, { status: 401, statusText: 'No autorizado' });
        const r = await p;
        expect(r).toEqual({
          correcto: false,
          fallo: 'credenciales',
          mensaje: MENSAJE_CREDENCIALES,
        });
        expect(sesion.estado()).toBe('sin-sesion');
      });
    }

    it('un 403 de terminal muestra un mensaje distinto', async () => {
      const { sesion, ctl } = preparar();
      const p = sesion.iniciar('ana', 'x');
      ctl
        .expectOne(`${API}/core/sesiones`)
        .flush(
          { tipo: 'acceso-denegado', codigo: 'core.sesion.dispositivo_no_autorizado' },
          { status: 403, statusText: 'Prohibido' },
        );
      const r = await p;
      expect(r).toEqual({ correcto: false, fallo: 'terminal', mensaje: MENSAJE_TERMINAL });
      expect(MENSAJE_TERMINAL).not.toBe(MENSAJE_CREDENCIALES);
    });

    it('sin respuesta del servidor y 500 tienen sus propios mensajes, sin trazas', async () => {
      const { sesion, ctl } = preparar();
      let p = sesion.iniciar('ana', 'x');
      ctl.expectOne(`${API}/core/sesiones`).error(new ProgressEvent('error'));
      const sinRed = await p;
      p = sesion.iniciar('ana', 'x');
      ctl
        .expectOne(`${API}/core/sesiones`)
        .flush({ mensaje: 'Traza: System.Exception' }, { status: 500, statusText: 'Error' });
      const caido = await p;
      expect(sinRed.correcto === false && sinRed.fallo).toBe('sin-red');
      expect(caido.correcto === false && caido.fallo).toBe('servidor');
      expect(caido.correcto === false && caido.mensaje).not.toMatch(/Traza|Exception/);
    });
  });

  describe('interceptor: encabezados', () => {
    it('agrega correlación y terminal a toda petición a la API, y Authorization solo con sesión', async () => {
      const { http, ctl } = await iniciada();
      http.get(`${API}/core/avisos`).subscribe();
      const r = ctl.expectOne(`${API}/core/avisos`);
      expect(r.request.headers.get('Authorization')).toBe('Bearer acceso-1');
      expect(r.request.headers.get('X-Dispositivo')).toBe(TERMINAL);
      expect(r.request.headers.get('X-Correlacion')).toMatch(/\S{8,}/);
      r.flush([]);
    });

    it('iniciar y renovar no llevan Authorization; la terminal sí', async () => {
      const { sesion, ctl } = preparar();
      void sesion.iniciar('ana', 'x');
      const r = ctl.expectOne(`${API}/core/sesiones`);
      expect(r.request.headers.has('Authorization')).toBe(false);
      expect(r.request.headers.get('X-Dispositivo')).toBe(TERMINAL);
      r.flush(inicio());
      await microtareas();
      await vi.advanceTimersByTimeAsync(VIDA_ACCESO_MS - MARGEN_RENOVACION_MS);
      const ren = ctl.expectOne(`${API}/core/sesiones/renovar`);
      expect(ren.request.headers.has('Authorization')).toBe(false);
      expect(ren.request.body).toEqual({ tokenRenovacion: 'renovacion-1' });
      ren.flush(tokens(2));
    });

    it('a otro destino no se le manda ningún encabezado propio ni el token', async () => {
      const { http, ctl } = await iniciada();
      http.get('https://ajeno.example/datos').subscribe();
      const r = ctl.expectOne('https://ajeno.example/datos');
      for (const h of ['Authorization', 'X-Dispositivo', 'X-Correlacion']) {
        expect(r.request.headers.has(h)).toBe(false);
      }
      r.flush({});
    });

    it('sin token de terminal en el entorno (producción) no se manda X-Dispositivo', () => {
      const { sesion, ctl } = preparar({ tokenTerminal: null });
      void sesion.iniciar('ana', 'x');
      const r = ctl.expectOne(`${API}/core/sesiones`);
      expect(r.request.headers.has('X-Dispositivo')).toBe(false);
      r.flush(inicio());
    });
  });

  describe('criterio 4: renovación', () => {
    it('renueva antes de vencer: no antes del margen, sí en el margen, y reprograma', async () => {
      const { ctl } = await iniciada();
      await vi.advanceTimersByTimeAsync(VIDA_ACCESO_MS - MARGEN_RENOVACION_MS - 1);
      ctl.expectNone(`${API}/core/sesiones/renovar`);
      await vi.advanceTimersByTimeAsync(1);
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokens(2));
      await microtareas();
      await vi.advanceTimersByTimeAsync(VIDA_ACCESO_MS - MARGEN_RENOVACION_MS);
      const otra = ctl.expectOne(`${API}/core/sesiones/renovar`);
      expect(otra.request.body).toEqual({ tokenRenovacion: 'renovacion-2' });
      otra.flush(tokens(3));
    });

    it('con un acceso muy corto, el margen es la quinta parte de su vida', async () => {
      const c = preparar();
      void c.sesion.iniciar('ana', 'x');
      c.ctl.expectOne(`${API}/core/sesiones`).flush({ ...inicio(), tokens: tokens(1, 10_000) });
      await microtareas();
      await vi.advanceTimersByTimeAsync(7_999);
      c.ctl.expectNone(`${API}/core/sesiones/renovar`);
      await vi.advanceTimersByTimeAsync(1);
      c.ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokens(2));
    });

    it('renovaciones que coinciden comparten una sola petición (el token rota en cada uso)', async () => {
      const { sesion, ctl } = await iniciada();
      const a = sesion.renovar();
      const b = sesion.renovar();
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokens(2));
      expect(await a).toBe('renovada');
      expect(await b).toBe('renovada');
    });

    it('un 401 en una petición renueva una sola vez, reintenta una sola vez y entrega la respuesta', async () => {
      const { http, ctl } = await iniciada();
      let datos: unknown;
      http.get(`${API}/core/avisos`).subscribe((d) => (datos = d));
      ctl.expectOne(`${API}/core/avisos`).flush(null, { status: 401, statusText: 'No autorizado' });
      await microtareas();
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokens(2));
      await microtareas();
      const reintento = ctl.expectOne(`${API}/core/avisos`);
      expect(reintento.request.headers.get('Authorization')).toBe('Bearer acceso-2');
      reintento.flush(['aviso']);
      expect(datos).toEqual(['aviso']);
    });

    it('si el reintento vuelve a dar 401, no renueva otra vez y pasa a reautenticación', async () => {
      const { http, sesion, ctl } = await iniciada();
      let estadoError = 0;
      http.get(`${API}/core/avisos`).subscribe({ error: (e) => (estadoError = e.status) });
      ctl.expectOne(`${API}/core/avisos`).flush(null, { status: 401, statusText: 'x' });
      await microtareas();
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokens(2));
      await microtareas();
      ctl.expectOne(`${API}/core/avisos`).flush(null, { status: 401, statusText: 'x' });
      await microtareas();
      ctl.expectNone(`${API}/core/sesiones/renovar`);
      expect(estadoError).toBe(401);
      expect(sesion.estado()).toBe('reautenticacion');
      expect(sesion.usuario()).toBe('ana');
    });

    it('si la renovación se rechaza, pasa a reautenticación (IT-013, criterio 2) y la petición falla con su 401', async () => {
      const { http, sesion, ctl } = await iniciada();
      let estadoError = 0;
      http.get(`${API}/core/avisos`).subscribe({ error: (e) => (estadoError = e.status) });
      ctl.expectOne(`${API}/core/avisos`).flush(null, { status: 401, statusText: 'x' });
      await microtareas();
      ctl
        .expectOne(`${API}/core/sesiones/renovar`)
        .flush({ tipo: 'autenticacion' }, { status: 401, statusText: 'x' });
      await microtareas();
      expect(estadoError).toBe(401);
      expect(sesion.estado()).toBe('reautenticacion');
      expect(sesion.tokenDeAcceso()).toBeNull();
      expect(sesion.motivoCierre()).toBeNull();
    });

    it('un 401 tardío con un token ya renovado no renueva de nuevo y reintenta con el vigente (m1)', async () => {
      const { http, sesion, ctl } = await iniciada();
      let datos: unknown;
      http.get(`${API}/core/avisos`).subscribe((d) => (datos = d));
      const vieja = ctl.expectOne(`${API}/core/avisos`);
      expect(vieja.request.headers.get('Authorization')).toBe('Bearer acceso-1');
      // Mientras esa petición está en vuelo, otra renovación cambia los tokens.
      const ren = sesion.renovar();
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokens(2));
      await ren;
      vieja.flush(null, { status: 401, statusText: 'x' });
      await microtareas();
      ctl.expectNone(`${API}/core/sesiones/renovar`);
      const reintento = ctl.expectOne(`${API}/core/avisos`);
      expect(reintento.request.headers.get('Authorization')).toBe('Bearer acceso-2');
      reintento.flush(['ok']);
      expect(datos).toEqual(['ok']);
    });

    it('varias peticiones con 401 a la vez provocan una sola renovación', async () => {
      const { http, ctl } = await iniciada();
      http.get(`${API}/a`).subscribe();
      http.get(`${API}/b`).subscribe();
      ctl.expectOne(`${API}/a`).flush(null, { status: 401, statusText: 'x' });
      ctl.expectOne(`${API}/b`).flush(null, { status: 401, statusText: 'x' });
      await microtareas();
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokens(2));
      await microtareas();
      ctl.expectOne(`${API}/a`).flush({});
      ctl.expectOne(`${API}/b`).flush({});
    });

    it('una falla de red al renovar no cierra la sesión y se reintenta', async () => {
      const { sesion, ctl } = await iniciada();
      await vi.advanceTimersByTimeAsync(VIDA_ACCESO_MS - MARGEN_RENOVACION_MS);
      ctl.expectOne(`${API}/core/sesiones/renovar`).error(new ProgressEvent('error'));
      await microtareas();
      expect(sesion.estado()).toBe('activa');
      await vi.advanceTimersByTimeAsync(REINTENTO_RENOVACION_MS);
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokens(2));
    });

    it('la renovación sigue el vencimiento que dicta el servidor, sin suponer una duración (DEC-085)', async () => {
      const c = preparar();
      void c.sesion.iniciar('ana', 'x');
      c.ctl
        .expectOne(`${API}/core/sesiones`)
        .flush({ ...inicio(), tokens: tokens(1, 10 * 3_600_000) });
      await microtareas();
      await vi.advanceTimersByTimeAsync(10 * 3_600_000 - MARGEN_RENOVACION_MS - 1);
      c.ctl.expectNone(`${API}/core/sesiones/renovar`);
      await vi.advanceTimersByTimeAsync(1);
      c.ctl.expectOne(`${API}/core/sesiones/renovar`).flush({}, { status: 401, statusText: 'x' });
      await microtareas();
      // Rechazada: pasa a reautenticación y no vuelve a intentar (sin bucle).
      expect(c.sesion.estado()).toBe('reautenticacion');
      await vi.advanceTimersByTimeAsync(10 * 3_600_000);
      c.ctl.expectNone(`${API}/core/sesiones/renovar`);
    });

    it('reloj de la terminal adelantado más que la vida del acceso: no hay bucle de renovaciones (B1)', async () => {
      const c = preparar();
      // El reloj local va 20 min adelante del servidor; el acceso dura 15 min.
      const fechaServidor = () => new Date(Date.now() - 20 * 60_000).toUTCString();
      const tokensServidor = (n: number) => ({
        ...tokens(n),
        accesoVenceEn: new Date(Date.now() - 20 * 60_000 + VIDA_ACCESO_MS).toISOString(),
      });
      void c.sesion.iniciar('ana', 'x');
      c.ctl
        .expectOne(`${API}/core/sesiones`)
        .flush({ ...inicio(), tokens: tokensServidor(1) }, { headers: { Date: fechaServidor() } });
      await microtareas();
      let renovaciones = 0;
      for (let seg = 0; seg < 120; seg++) {
        await vi.advanceTimersByTimeAsync(1_000);
        for (const r of c.ctl.match(`${API}/core/sesiones/renovar`)) {
          renovaciones++;
          r.flush(tokensServidor(2 + renovaciones), { headers: { Date: fechaServidor() } });
        }
      }
      expect(renovaciones).toBe(0);
    });

    it('sin cabecera Date y con reloj adelantado, el piso limita a una renovación programada por minuto (B1)', async () => {
      const c = preparar();
      const vencido = () => ({
        ...tokens(1),
        accesoVenceEn: new Date(Date.now() - 5 * 60_000).toISOString(),
      });
      void c.sesion.iniciar('ana', 'x');
      c.ctl.expectOne(`${API}/core/sesiones`).flush({ ...inicio(), tokens: vencido() });
      await microtareas();
      let renovaciones = 0;
      for (let seg = 0; seg < 180; seg++) {
        await vi.advanceTimersByTimeAsync(1_000);
        for (const r of c.ctl.match(`${API}/core/sesiones/renovar`)) {
          renovaciones++;
          r.flush(vencido());
        }
      }
      expect(renovaciones).toBeLessThanOrEqual(180 / (INTERVALO_MINIMO_RENOVACION_MS / 1000) + 1);
      expect(renovaciones).toBeGreaterThan(0);
    });

    it('un 401 de la renovación programada pasa a reautenticación, no cierra (IT-013, criterio 2)', async () => {
      const { sesion, ctl } = await iniciada();
      await vi.advanceTimersByTimeAsync(VIDA_ACCESO_MS - MARGEN_RENOVACION_MS);
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush({}, { status: 401, statusText: 'x' });
      await microtareas();
      expect(sesion.estado()).toBe('reautenticacion');
      expect(sesion.conAcceso()).toBe(true);
    });
  });

  describe('403 y cierre', () => {
    it('403 de terminal en una petición no cierra: pasa a terminal-no-autorizada y conserva el usuario (DEC-090)', async () => {
      const { http, sesion, ctl } = await iniciada();
      http.get(`${API}/x`).subscribe({ error: () => undefined });
      ctl
        .expectOne(`${API}/x`)
        .flush(
          { codigo: 'core.sesion.dispositivo_no_autorizado' },
          { status: 403, statusText: 'x' },
        );
      expect(sesion.estado()).toBe('terminal-no-autorizada');
      expect(sesion.conAcceso()).toBe(true);
      expect(sesion.usuario()).toBe('ana');
      expect(sesion.motivoCierre()).toBeNull();
      expect(sesion.tokenDeAcceso()).toBeNull();
    });

    it('IT-029 C4: el 403 modulo_no_admitido avisa que ESTA PC no abre el módulo, no que falte permiso', async () => {
      const { http, sesion, ctl } = await iniciada();
      http.get(`${API}/x`).subscribe({ error: () => undefined });
      ctl
        .expectOne(`${API}/x`)
        .flush({ codigo: 'syn.dispositivo.modulo_no_admitido' }, { status: 403, statusText: 'x' });
      expect(sesion.estado()).toBe('activa');
      expect(TestBed.inject(NotificacionServicio).actual()?.texto).toBe(
        'Esta PC no abre ese módulo. Úselo desde otra PC de la sucursal o pida al administrador que cambie el tipo de esta PC.',
      );
    });

    it('403 por permiso no cierra la sesión: avisa que no tiene permiso', async () => {
      const { http, sesion, ctl } = await iniciada();
      http.get(`${API}/x`).subscribe({ error: () => undefined });
      ctl
        .expectOne(`${API}/x`)
        .flush({ codigo: 'core.permiso.denegado' }, { status: 403, statusText: 'x' });
      expect(sesion.estado()).toBe('activa');
      expect(TestBed.inject(NotificacionServicio).actual()?.texto).toBe(MENSAJE_SIN_PERMISO);
      TestBed.inject(NotificacionServicio).limpiar();
    });

    it('cerrar muestra el inicio al instante y avisa al servidor con el token que tenía', async () => {
      const { sesion, ctl } = await iniciada();
      const p = sesion.cerrar();
      expect(sesion.estado()).toBe('sin-sesion');
      expect(sesion.motivoCierre()).toBe('usuario');
      const r = ctl.expectOne((q) => q.method === 'DELETE');
      expect(r.request.headers.get('Authorization')).toBe('Bearer acceso-1');
      r.flush(null, { status: 204, statusText: 'x' });
      await p;
      expect(sesion.tokenDeAcceso()).toBeNull();
    });

    it('una falla de red en un petición avisa a la conexión para comprobar el servidor', async () => {
      const { http, ctl } = await iniciada();
      const conexion = TestBed.inject(ConexionServicio);
      const avisar = vi.spyOn(conexion, 'reportarFallaDeRed');
      http.get(`${API}/x`).subscribe({ error: () => undefined });
      ctl.expectOne(`${API}/x`).error(new ProgressEvent('error'));
      expect(avisar).toHaveBeenCalledOnce();
    });
  });

  describe('bloqueo y desbloqueo', () => {
    it('bloquear solo cambia el estado; sin sesión no hace nada', async () => {
      const { sesion } = await iniciada();
      sesion.bloquear();
      expect(sesion.estado()).toBe('bloqueada');
      expect(sesion.conAcceso()).toBe(true);
    });

    it('desbloquear con la contraseña correcta abre sesión nueva y cierra la anterior', async () => {
      const { sesion, ctl } = await iniciada(1);
      sesion.bloquear();
      const p = sesion.desbloquear('secreta-123');
      const nueva = ctl.expectOne(`${API}/core/sesiones`);
      expect(nueva.request.body).toEqual({ nombreAcceso: 'ana', contrasena: 'secreta-123' });
      nueva.flush(inicio(2));
      expect((await p).correcto).toBe(true);
      expect(sesion.estado()).toBe('activa');
      const cierre = ctl.expectOne((q) => q.method === 'DELETE');
      expect(cierre.request.headers.get('Authorization')).toBe('Bearer acceso-1');
      cierre.flush(null, { status: 204, statusText: 'x' });
      expect(sesion.tokenDeAcceso()).toBe('acceso-2');
    });

    it('con contraseña mala sigue bloqueada y dice lo mismo que el inicio de sesión', async () => {
      const { sesion, ctl } = await iniciada();
      sesion.bloquear();
      const p = sesion.desbloquear('mala');
      ctl.expectOne(`${API}/core/sesiones`).flush({}, { status: 401, statusText: 'x' });
      const r = await p;
      expect(r.correcto === false && r.mensaje).toBe(MENSAJE_CREDENCIALES);
      expect(sesion.estado()).toBe('bloqueada');
    });

    it('desbloquear sin estar bloqueada no abre nada', async () => {
      const { sesion, ctl } = await iniciada();
      const r = await sesion.desbloquear('x');
      expect(r.correcto).toBe(false);
      ctl.expectNone(`${API}/core/sesiones`);
    });
  });
  describe('reautenticación (IT-013; DEC-088 a)', () => {
    it('vencer descarta los tokens, conserva al usuario y no es un cierre (IT-013, criterio 2)', async () => {
      const { sesion } = await iniciada();
      sesion.vencer();
      expect(sesion.estado()).toBe('reautenticacion');
      expect(sesion.tokenDeAcceso()).toBeNull();
      expect(sesion.usuario()).toBe('ana');
      expect(sesion.motivoCierre()).toBeNull();
      expect(sesion.conAcceso()).toBe(true);
    });

    it('vencer también aplica desde el bloqueo; sin sesión no hace nada', async () => {
      const { sesion } = await iniciada();
      sesion.bloquear();
      sesion.vencer();
      expect(sesion.estado()).toBe('reautenticacion');
      sesion.cerrarLocal('usuario');
      sesion.vencer();
      expect(sesion.estado()).toBe('sin-sesion');
    });

    it('al llegar la hora de vencimiento de la renovación pasa a reautenticación sin esperar un 401', async () => {
      const c = preparar();
      const p = c.sesion.iniciar('ana', 'secreta-123');
      const r = inicio();
      r.tokens.renovacionVenceEn = new Date(Date.now() + 3_600_000).toISOString();
      c.ctl.expectOne(`${API}/core/sesiones`).flush(r);
      await p;
      await vi.advanceTimersByTimeAsync(3_599_000);
      expect(c.sesion.estado()).toBe('activa');
      await vi.advanceTimersByTimeAsync(2_000);
      expect(c.sesion.estado()).toBe('reautenticacion');
      expect(c.sesion.tokenDeAcceso()).toBeNull();
    });

    it('la renovación rechazada con 403 de terminal pasa a terminal-no-autorizada: no hay con qué reautenticar', async () => {
      const { sesion, ctl } = await iniciada();
      await vi.advanceTimersByTimeAsync(VIDA_ACCESO_MS - MARGEN_RENOVACION_MS);
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush({}, { status: 403, statusText: 'x' });
      await microtareas();
      expect(sesion.estado()).toBe('terminal-no-autorizada');
      expect(sesion.motivoCierre()).toBeNull();
      expect(sesion.usuario()).toBe('ana');
    });

    it('la contraseña correcta del mismo usuario devuelve al trabajo con tokens nuevos (criterio 3)', async () => {
      const { sesion, ctl } = await iniciada();
      sesion.vencer();
      const p = sesion.reautenticar('secreta-123');
      const nueva = ctl.expectOne(`${API}/core/sesiones`);
      expect(nueva.request.body).toEqual({ nombreAcceso: 'ana', contrasena: 'secreta-123' });
      nueva.flush(inicio(2));
      expect((await p).correcto).toBe(true);
      expect(sesion.estado()).toBe('activa');
      expect(sesion.tokenDeAcceso()).toBe('acceso-2');
      ctl.expectNone((q) => q.method === 'DELETE');
    });

    it('una contraseña mala mantiene la reautenticación con el mensaje uniforme (criterio 3)', async () => {
      const { sesion, ctl } = await iniciada();
      sesion.vencer();
      const p = sesion.reautenticar('mala');
      ctl.expectOne(`${API}/core/sesiones`).flush({}, { status: 401, statusText: 'x' });
      const r = await p;
      // Un 401 al reautenticar puede ser una sucursal suspendida: no se culpa solo a la contraseña.
      expect(r.correcto === false && r.mensaje).toBe(MENSAJE_ACCESO_NO_DISPONIBLE);
      expect(MENSAJE_ACCESO_NO_DISPONIBLE).not.toBe(MENSAJE_CREDENCIALES);
      expect(sesion.estado()).toBe('reautenticacion');
      expect(sesion.tokenDeAcceso()).toBeNull();
    });

    it('reautenticar fuera de ese estado no abre nada', async () => {
      const { sesion, ctl } = await iniciada();
      const r = await sesion.reautenticar('x');
      expect(r.correcto).toBe(false);
      ctl.expectNone(`${API}/core/sesiones`);
    });

    it('en reautenticación las peticiones no llevan token y un 401 no vuelve a renovar', async () => {
      const { http, sesion, ctl } = await iniciada();
      sesion.vencer();
      http.get(`${API}/x`).subscribe({ error: () => undefined });
      const q = ctl.expectOne(`${API}/x`);
      expect(q.request.headers.has('Authorization')).toBe(false);
      q.flush(null, { status: 401, statusText: 'x' });
      await microtareas();
      ctl.expectNone(`${API}/core/sesiones/renovar`);
      expect(sesion.estado()).toBe('reautenticacion');
    });

    it('un 401 tardío de la sesión anterior, ya reautenticada, renueva con la nueva y reintenta', async () => {
      const { http, sesion, ctl } = await iniciada(1);
      let respuesta: unknown = null;
      http.get(`${API}/x`).subscribe((r) => (respuesta = r));
      const vieja = ctl.expectOne(`${API}/x`);
      sesion.vencer();
      const p = sesion.reautenticar('secreta-123');
      ctl.expectOne(`${API}/core/sesiones`).flush(inicio(2));
      await p;
      vieja.flush(null, { status: 401, statusText: 'x' });
      await microtareas();
      ctl.expectNone(`${API}/core/sesiones/renovar`);
      const reintento = ctl.expectOne(`${API}/x`);
      expect(reintento.request.headers.get('Authorization')).toBe('Bearer acceso-2');
      reintento.flush({ ok: 1 });
      expect(respuesta).toEqual({ ok: 1 });
    });
  });

  describe('cierre explícito y captura (IT-013, criterio 4)', () => {
    it('sin captura, solicitarCierre cierra de inmediato y no pregunta', async () => {
      const { sesion, ctl } = await iniciada();
      sesion.solicitarCierre();
      expect(sesion.cierrePendiente()).toBe(false);
      expect(sesion.estado()).toBe('sin-sesion');
      expect(sesion.motivoCierre()).toBe('usuario');
      ctl.expectOne((q) => q.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
    });

    it('con captura, pide confirmación y no cierra; cancelar la deja como estaba', async () => {
      const { sesion } = await iniciada();
      TestBed.inject(CapturaServicio).registrar(() => true);
      sesion.solicitarCierre();
      expect(sesion.cierrePendiente()).toBe(true);
      expect(sesion.estado()).toBe('activa');
      sesion.cancelarCierre();
      expect(sesion.cierrePendiente()).toBe(false);
      expect(sesion.estado()).toBe('activa');
    });

    it('confirmar descarta: cierra la sesión y la confirmación se quita', async () => {
      const { sesion, ctl } = await iniciada();
      TestBed.inject(CapturaServicio).registrar(() => true);
      sesion.solicitarCierre();
      const p = sesion.confirmarCierre();
      expect(sesion.estado()).toBe('sin-sesion');
      expect(sesion.cierrePendiente()).toBe(false);
      ctl.expectOne((q) => q.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
      await p;
    });

    it('en reautenticación, cerrar con captura también pide confirmación y no avisa al servidor', async () => {
      const { sesion, ctl } = await iniciada();
      TestBed.inject(CapturaServicio).registrar(() => true);
      sesion.vencer();
      sesion.solicitarCierre();
      expect(sesion.cierrePendiente()).toBe(true);
      await sesion.confirmarCierre();
      expect(sesion.estado()).toBe('sin-sesion');
      ctl.expectNone((q) => q.method === 'DELETE');
    });

    it('una fuente que ya no tiene captura, o dada de baja, no cuenta', async () => {
      const { sesion } = await iniciada();
      let hay = true;
      const baja = TestBed.inject(CapturaServicio).registrar(() => hay);
      hay = false;
      expect(TestBed.inject(CapturaServicio).hay()).toBe(false);
      hay = true;
      baja();
      expect(TestBed.inject(CapturaServicio).hay()).toBe(false);
      sesion.solicitarCierre();
      expect(sesion.estado()).toBe('sin-sesion');
    });
  });

  describe('carrera de cierre (IT-014, criterio 2)', () => {
    it('cerrar con el desbloqueo en vuelo: la respuesta se ignora, la sesión no revive y la que abrió el servidor se cierra', async () => {
      const { sesion, ctl } = await iniciada(1);
      sesion.bloquear();
      const p = sesion.desbloquear('secreta-123');
      const inicioEnVuelo = ctl.expectOne(`${API}/core/sesiones`);
      const cierre = sesion.cerrar();
      ctl.expectOne((q) => q.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
      await cierre;
      inicioEnVuelo.flush(inicio(2));
      const r = await p;
      expect(r).toMatchObject({ correcto: false, fallo: 'cancelado' });
      expect(sesion.estado()).toBe('sin-sesion');
      expect(sesion.tokenDeAcceso()).toBeNull();
      expect(sesion.usuario()).toBeNull();
      // La sesión nueva que el servidor ya había abierto no queda huérfana.
      const huerfana = ctl.expectOne((q) => q.method === 'DELETE');
      expect(huerfana.request.headers.get('Authorization')).toBe('Bearer acceso-2');
      huerfana.flush(null, { status: 204, statusText: 'x' });
      ctl.expectNone(`${API}/core/sesiones/permisos`);
    });

    it('cerrar con la reautenticación en vuelo: la respuesta se ignora y no se piden permisos', async () => {
      const { sesion, ctl } = await iniciada(1);
      sesion.vencer();
      const p = sesion.reautenticar('secreta-123');
      const inicioEnVuelo = ctl.expectOne(`${API}/core/sesiones`);
      sesion.solicitarCierre();
      expect(sesion.estado()).toBe('sin-sesion');
      inicioEnVuelo.flush(inicio(2));
      expect((await p).correcto).toBe(false);
      expect(sesion.estado()).toBe('sin-sesion');
      expect(sesion.tokenDeAcceso()).toBeNull();
      ctl.expectOne((q) => q.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
      ctl.expectNone(`${API}/core/sesiones/permisos`);
    });

    it('un rechazo que llega después del cierre tampoco se muestra: es «cancelado», no «credenciales»', async () => {
      const { sesion, ctl } = await iniciada(1);
      sesion.vencer();
      const p = sesion.reautenticar('mala');
      const inicioEnVuelo = ctl.expectOne(`${API}/core/sesiones`);
      sesion.cerrarLocal('usuario');
      inicioEnVuelo.flush({}, { status: 401, statusText: 'x' });
      expect(await p).toEqual({ correcto: false, fallo: 'cancelado', mensaje: '' });
    });
  });

  describe('terminal revocada (IT-014, criterio 3; DEC-090)', () => {
    const rechazoDeTerminal = () => ({
      cuerpo: { tipo: 'acceso-denegado', codigo: 'core.sesion.dispositivo_no_autorizado' },
      opciones: { status: 403, statusText: 'Prohibido' },
    });

    it('un 403 al desbloquear lleva a terminal-no-autorizada sin descartar nada', async () => {
      const { sesion, ctl } = await iniciada();
      sesion.bloquear();
      const p = sesion.desbloquear('secreta-123');
      const r403 = rechazoDeTerminal();
      ctl.expectOne(`${API}/core/sesiones`).flush(r403.cuerpo, r403.opciones);
      const r = await p;
      expect(r).toMatchObject({ correcto: false, fallo: 'terminal' });
      expect(sesion.estado()).toBe('terminal-no-autorizada');
      expect(sesion.usuario()).toBe('ana');
    });

    it('un 403 al reautenticar lleva a terminal-no-autorizada', async () => {
      const { sesion, ctl } = await iniciada();
      sesion.vencer();
      const p = sesion.reautenticar('secreta-123');
      const r403 = rechazoDeTerminal();
      ctl.expectOne(`${API}/core/sesiones`).flush(r403.cuerpo, r403.opciones);
      await p;
      expect(sesion.estado()).toBe('terminal-no-autorizada');
    });

    it('un 403 al iniciar sesión sin pantalla abierta solo avisa: sigue sin sesión', async () => {
      const { sesion, ctl } = preparar();
      const p = sesion.iniciar('ana', 'x');
      const r403 = rechazoDeTerminal();
      ctl.expectOne(`${API}/core/sesiones`).flush(r403.cuerpo, r403.opciones);
      await p;
      expect(sesion.estado()).toBe('sin-sesion');
    });

    it('no se puede reautenticar ni desbloquear desde ahí: no se envía nada', async () => {
      const { sesion, ctl } = await iniciada();
      sesion.revocarTerminal();
      expect((await sesion.reautenticar('secreta-123')).correcto).toBe(false);
      expect((await sesion.desbloquear('secreta-123')).correcto).toBe(false);
      sesion.bloquear();
      sesion.vencer();
      expect(sesion.estado()).toBe('terminal-no-autorizada');
      ctl.expectNone(() => true);
    });

    it('con el vencimiento y las renovaciones detenidos: pasan las horas y nada cambia', async () => {
      const { sesion, ctl } = await iniciada();
      sesion.revocarTerminal();
      await vi.advanceTimersByTimeAsync(13 * 3_600_000);
      expect(sesion.estado()).toBe('terminal-no-autorizada');
      ctl.expectNone(() => true);
    });

    it('solo el cierre explícito sale: no avisa al servidor (no hay token) y deja el motivo «usuario»', async () => {
      const { sesion, ctl } = await iniciada();
      sesion.revocarTerminal();
      await sesion.cerrar();
      expect(sesion.estado()).toBe('sin-sesion');
      expect(sesion.motivoCierre()).toBe('usuario');
      ctl.expectNone(() => true);
    });

    it('con captura, solicitarCierre pregunta primero; sin revocación en curso no hay estado', async () => {
      const { sesion } = await iniciada();
      const captura = TestBed.inject(CapturaServicio);
      const baja = captura.registrar(() => true);
      sesion.revocarTerminal();
      sesion.solicitarCierre();
      expect(sesion.cierrePendiente()).toBe(true);
      expect(sesion.estado()).toBe('terminal-no-autorizada');
      baja();
    });

    it('revocarTerminal sin sesión no hace nada', async () => {
      const { sesion } = preparar();
      sesion.revocarTerminal();
      expect(sesion.estado()).toBe('sin-sesion');
    });

    it('una respuesta de desbloqueo que llega después de la revocación se ignora', async () => {
      const { sesion, ctl } = await iniciada();
      sesion.bloquear();
      const p = sesion.desbloquear('secreta-123');
      const enVuelo = ctl.expectOne(`${API}/core/sesiones`);
      sesion.revocarTerminal();
      enVuelo.flush(inicio(2));
      expect(await p).toMatchObject({ fallo: 'cancelado' });
      expect(sesion.estado()).toBe('terminal-no-autorizada');
      expect(sesion.tokenDeAcceso()).toBeNull();
      ctl.expectOne((q) => q.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
    });
  });

  describe('permisos de la sesión (IT-014, criterio 5)', () => {
    it('al iniciar los pide con el token de la sesión y los guarda solo en memoria', async () => {
      const c = preparar();
      const p = c.sesion.iniciar('ana', 'x');
      c.ctl.expectOne(`${API}/core/sesiones`).flush(inicio());
      await p;
      expect(c.sesion.permisosListos()).toBe(false);
      const q = c.ctl.expectOne(`${API}/core/sesiones/permisos`);
      expect(q.request.method).toBe('GET');
      expect(q.request.headers.get('Authorization')).toBe('Bearer acceso-1');
      q.flush({ permisos: [{ permiso: 'core.usuario.administrar', limite: null }] });
      await microtareas();
      expect(c.sesion.permisos()).toEqual([{ permiso: 'core.usuario.administrar', limite: null }]);
      expect(c.sesion.permisosListos()).toBe(true);
      expect(JSON.stringify({ ...localStorage, ...sessionStorage }) + document.cookie).not.toMatch(
        /core\.usuario/,
      );
    });

    it('al reautenticar y al desbloquear vuelve a pedirlos', async () => {
      const { sesion, ctl } = await iniciada(1);
      sesion.vencer();
      let p = sesion.reautenticar('secreta-123');
      ctl.expectOne(`${API}/core/sesiones`).flush(inicio(2));
      await p;
      ctl
        .expectOne(`${API}/core/sesiones/permisos`)
        .flush({ permisos: [{ permiso: 'ven.venta.crear', limite: null }] });
      await microtareas();
      expect(sesion.permisos().map((x) => x.permiso)).toEqual(['ven.venta.crear']);
      sesion.bloquear();
      p = sesion.desbloquear('secreta-123');
      ctl.expectOne(`${API}/core/sesiones`).flush(inicio(3));
      await p;
      ctl.expectOne((q) => q.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
      await microtareas();
      expect(sesion.permisos()).toEqual([]);
    });

    it('con la sesión vencida los permisos se conservan; al cerrar se borran', async () => {
      const { sesion, ctl } = preparar();
      const p = sesion.iniciar('ana', 'x');
      ctl.expectOne(`${API}/core/sesiones`).flush(inicio());
      await p;
      ctl
        .expectOne(`${API}/core/sesiones/permisos`)
        .flush({ permisos: [{ permiso: 'inv.existencia.consultar', limite: null }] });
      await microtareas();
      sesion.vencer();
      expect(sesion.permisos()).toHaveLength(1);
      sesion.cerrarLocal('usuario');
      expect(sesion.permisos()).toEqual([]);
      expect(sesion.permisosListos()).toBe(false);
    });

    it('si la consulta falla, quedan vacíos, se registra el error sin cuerpo y se marca como lista', async () => {
      const registro = vi.spyOn(console, 'error').mockImplementation(() => undefined);
      const { sesion, ctl } = preparar();
      const p = sesion.iniciar('ana', 'x');
      ctl.expectOne(`${API}/core/sesiones`).flush(inicio());
      await p;
      ctl
        .expectOne(`${API}/core/sesiones/permisos`)
        .flush({ mensaje: 'Traza: System.Exception' }, { status: 500, statusText: 'x' });
      await microtareas();
      expect(sesion.permisos()).toEqual([]);
      expect(sesion.permisosListos()).toBe(true);
      expect(sesion.estado()).toBe('activa');
      expect(registro).toHaveBeenCalledTimes(1);
      expect(JSON.stringify(registro.mock.calls)).not.toMatch(/Traza|System/);
      registro.mockRestore();
    });

    it('una respuesta de permisos que llega después del cierre se ignora', async () => {
      const { sesion, ctl } = preparar();
      const p = sesion.iniciar('ana', 'x');
      ctl.expectOne(`${API}/core/sesiones`).flush(inicio());
      await p;
      const q = ctl.expectOne(`${API}/core/sesiones/permisos`);
      sesion.cerrarLocal('usuario');
      q.flush({ permisos: [{ permiso: 'core.usuario.administrar', limite: null }] });
      await microtareas();
      expect(sesion.permisos()).toEqual([]);
      expect(sesion.permisosListos()).toBe(false);
    });
  });

  describe('vencimiento por reloj (IT-014, criterio 7; menores de IT-013)', () => {
    const conRenovacion = (venceEn: number) => ({
      ...inicio(),
      tokens: { ...tokens(1), renovacionVenceEn: new Date(venceEn).toISOString() },
    });

    it('M23: con la hora del servidor ya pasada vence casi al instante: no antes de un segundo, sí después', async () => {
      const c = preparar();
      const p = c.sesion.iniciar('ana', 'x');
      c.ctl.expectOne(`${API}/core/sesiones`).flush(conRenovacion(Date.now() - 3_600_000), {
        headers: { Date: new Date().toUTCString() },
      });
      await p;
      await vi.advanceTimersByTimeAsync(900);
      expect(c.sesion.estado()).toBe('activa');
      await vi.advanceTimersByTimeAsync(300);
      expect(c.sesion.estado()).toBe('reautenticacion');
    });

    it('M24: con el reloj de la terminal 2 h adelantado y la cabecera Date, vence con la hora del servidor, no la local', async () => {
      const c = preparar();
      const adelanto = 2 * 3_600_000;
      const p = c.sesion.iniciar('ana', 'x');
      // Servidor: una hora de renovación por delante; la terminal cree que ya pasó hace una hora.
      c.ctl
        .expectOne(`${API}/core/sesiones`)
        .flush(conRenovacion(Date.now() - adelanto + 3_600_000), {
          headers: { Date: new Date(Date.now() - adelanto).toUTCString() },
        });
      await p;
      await vi.advanceTimersByTimeAsync(3_600_000 - 5_000);
      expect(c.sesion.estado()).toBe('activa');
      await vi.advanceTimersByTimeAsync(10_000);
      expect(c.sesion.estado()).toBe('reautenticacion');
    });

    it('sin cabecera Date y con un vencimiento que parece pasado no vence de inmediato: espera el mínimo documentado', async () => {
      const c = preparar();
      const p = c.sesion.iniciar('ana', 'x');
      c.ctl.expectOne(`${API}/core/sesiones`).flush(conRenovacion(Date.now() - 3_600_000));
      await p;
      await vi.advanceTimersByTimeAsync(ESPERA_MINIMA_VENCIMIENTO_SIN_FECHA_MS - 1_000);
      expect(c.sesion.estado()).toBe('activa');
      await vi.advanceTimersByTimeAsync(2_000);
      expect(c.sesion.estado()).toBe('reautenticacion');
    });
  });

  describe('cambio de contraseña obligatorio (IT-014, criterio 6)', () => {
    async function pendiente() {
      const c = preparar();
      const p = c.sesion.iniciar('ana', 'x');
      c.ctl.expectOne(`${API}/core/sesiones`).flush({ ...inicio(), debeCambiarContrasena: true });
      await p;
      c.ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
      return c;
    }

    it('un 422 datos_invalidos muestra los motivos del servidor, sin contradecir su política de largo', async () => {
      const { sesion, ctl } = await pendiente();
      const p = sesion.cambiarContrasena('actual1', 'corta');
      ctl.expectOne(`${API}/core/sesiones/contrasena`).flush(
        {
          codigo: 'core.datos_invalidos',
          detalle: [
            { campo: 'contrasenaNueva', mensaje: 'Debe tener al menos 10 caracteres.' },
            { campo: 'x', mensaje: 'y'.repeat(500) },
            { campo: 'a', mensaje: 'Uno.' },
            { campo: 'b', mensaje: 'Dos.' },
            { campo: 'c', mensaje: 'Tres.' },
          ],
        },
        { status: 422, statusText: 'x' },
      );
      const r = await p;
      expect(r.correcto === false && r.mensaje).toBe(
        `${MENSAJE_CONTRASENA_NUEVA} Debe tener al menos 10 caracteres. Uno. Dos.`,
      );
    });

    it('exigirCambioDeContrasena solo cuenta con la sesión activa', async () => {
      const { sesion } = await iniciada();
      sesion.vencer();
      sesion.exigirCambioDeContrasena();
      expect(sesion.debeCambiarContrasena()).toBe(false);
      sesion.cerrarLocal('usuario');
      sesion.exigirCambioDeContrasena();
      expect(sesion.debeCambiarContrasena()).toBe(false);
    });

    it('403 debe_cambiar_contrasena en una petición abre la pantalla de cambio y no avisa «sin permiso»', async () => {
      const { http, sesion, ctl } = await iniciada();
      expect(sesion.debeCambiarContrasena()).toBe(false);
      http.get(`${API}/x`).subscribe({ error: () => undefined });
      ctl
        .expectOne(`${API}/x`)
        .flush({ codigo: 'core.sesion.debe_cambiar_contrasena' }, { status: 403, statusText: 'x' });
      expect(sesion.estado()).toBe('activa');
      expect(sesion.debeCambiarContrasena()).toBe(true);
      expect(TestBed.inject(NotificacionServicio).actual()).toBeNull();
    });

    it('con 204 apaga la bandera, conserva los tokens de la sesión y envía los dos campos del contrato', async () => {
      const { sesion, ctl } = await pendiente();
      expect(sesion.debeCambiarContrasena()).toBe(true);
      const p = sesion.cambiarContrasena('actual1', 'nueva2');
      const q = ctl.expectOne(`${API}/core/sesiones/contrasena`);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toEqual({ contrasenaActual: 'actual1', contrasenaNueva: 'nueva2' });
      expect(q.request.headers.get('Authorization')).toBe('Bearer acceso-1');
      q.flush(null, { status: 204, statusText: 'No Content' });
      expect(await p).toEqual({ correcto: true });
      expect(sesion.debeCambiarContrasena()).toBe(false);
      expect(sesion.estado()).toBe('activa');
      expect(sesion.tokenDeAcceso()).toBe('acceso-1');
    });

    const casos422 = [
      ['core.usuario.contrasena_actual_incorrecta', 'contrasena-actual', MENSAJE_CONTRASENA_ACTUAL],
      ['core.usuario.bloqueo_temporal', 'bloqueo', MENSAJE_BLOQUEO_TEMPORAL],
      ['core.datos_invalidos', 'datos', MENSAJE_CONTRASENA_NUEVA],
    ] as const;
    for (const [codigo, fallo, mensaje] of casos422) {
      it(`un 422 «${codigo}» muestra su mensaje y no libera el cascarón`, async () => {
        const { sesion, ctl } = await pendiente();
        const p = sesion.cambiarContrasena('actual1', 'nueva2');
        ctl
          .expectOne(`${API}/core/sesiones/contrasena`)
          .flush(
            { tipo: 'regla-de-negocio', codigo, mensaje: 'Detalle interno: tabla core_usuario' },
            { status: 422, statusText: 'x' },
          );
        const r = await p;
        expect(r).toEqual({ correcto: false, fallo, mensaje });
        expect(mensaje).not.toMatch(/tabla|core_|interno/i);
        expect(sesion.debeCambiarContrasena()).toBe(true);
      });
    }

    it('sin red y 500 tienen sus mensajes; un 422 con otro código no inventa el motivo', async () => {
      const { sesion, ctl } = await pendiente();
      let p = sesion.cambiarContrasena('a', 'b');
      ctl.expectOne(`${API}/core/sesiones/contrasena`).error(new ProgressEvent('error'));
      expect(await p).toMatchObject({ fallo: 'sin-red' });
      p = sesion.cambiarContrasena('a', 'b');
      ctl
        .expectOne(`${API}/core/sesiones/contrasena`)
        .flush({ mensaje: 'Traza' }, { status: 500, statusText: 'x' });
      expect(await p).toEqual({ correcto: false, fallo: 'servidor', mensaje: MENSAJE_SERVIDOR });
      p = sesion.cambiarContrasena('a', 'b');
      ctl
        .expectOne(`${API}/core/sesiones/contrasena`)
        .flush({ codigo: 'core.otro' }, { status: 422, statusText: 'x' });
      expect(await p).toMatchObject({ fallo: 'servidor' });
      expect(sesion.debeCambiarContrasena()).toBe(true);
    });
  });
});

describe('un 401 de la sesión anterior (IT-347, H2; DEC-088 a)', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    vi.useRealTimers();
  });

  const VENTA = `${API}/ven/prueba`;
  const NO_AUTORIZADO = { status: 401, statusText: 'Unauthorized' };

  async function conEscrituraPendiente() {
    const c = await iniciada();
    const fallos: number[] = [];
    c.http.post(VENTA, {}).subscribe({ error: (e: { status: number }) => fallos.push(e.status) });
    return { ...c, primera: c.ctl.expectOne(VENTA), fallos };
  }

  async function entrarOtra(c: Awaited<ReturnType<typeof conEscrituraPendiente>>) {
    const p = c.sesion.iniciar('beto', 'secreta-456');
    c.ctl.expectOne(`${API}/core/sesiones`).flush({ ...inicio(2), usuarioId: 'u2' });
    await p;
    c.ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
  }

  it('no se repite con la sesión de la persona nueva ni toca su sesión', async () => {
    const c = await conEscrituraPendiente();
    void c.sesion.cerrar();
    c.ctl.expectOne((r) => r.method === 'DELETE').flush(null);
    await entrarOtra(c);
    c.primera.flush(null, NO_AUTORIZADO);
    await microtareas();
    c.ctl.expectNone(VENTA);
    c.ctl.expectNone(`${API}/core/sesiones/renovar`);
    expect(c.fallos).toEqual([401]);
    expect(c.sesion.estado()).toBe('activa');
  });

  it('si la sesión se cierra mientras se renueva, tampoco se repite', async () => {
    const c = await conEscrituraPendiente();
    c.primera.flush(null, NO_AUTORIZADO);
    const renovacion = c.ctl.expectOne(`${API}/core/sesiones/renovar`);
    c.sesion.cerrarLocal('usuario');
    await entrarOtra(c);
    renovacion.flush(tokens(3));
    await microtareas();
    c.ctl.expectNone(VENTA);
    expect(c.fallos).toEqual([401]);
  });

  it('control: con una renovación de la misma sesión sí se repite', async () => {
    const c = await conEscrituraPendiente();
    c.primera.flush(null, NO_AUTORIZADO);
    c.ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokens(2));
    await microtareas();
    const segunda = c.ctl.expectOne(VENTA);
    expect(segunda.request.headers.get('Authorization')).toBe('Bearer acceso-2');
    segunda.flush({});
  });

  it('control: con la reautenticación de la misma persona sí se repite', async () => {
    const c = await conEscrituraPendiente();
    c.sesion.vencer();
    const p = c.sesion.reautenticar('secreta-123');
    c.ctl.expectOne(`${API}/core/sesiones`).flush(inicio(2));
    await p;
    c.ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
    c.primera.flush(null, NO_AUTORIZADO);
    await microtareas();
    const segunda = c.ctl.expectOne(VENTA);
    expect(segunda.request.headers.get('Authorization')).toBe('Bearer acceso-2');
    segunda.flush({});
  });
});

describe('SesionServicio.contextoDeSesion (IT-493; contrato de IT-492)', () => {
  const CTX = {
    empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
    sucursal: { id: 's-1', codigo: 'CEN', nombre: 'Centro' },
  };
  it('AC-493-01: pide GET /core/sesiones/contexto sin cuerpo y devuelve el contexto', async () => {
    const { sesion, ctl } = preparar();
    const p = sesion.contextoDeSesion();
    const q = ctl.expectOne(`${API}/core/sesiones/contexto`);
    expect(q.request.method).toBe('GET');
    q.flush(CTX);
    expect(await p).toEqual(CTX);
  });
  it('AC-493-03: 403, 404 o una forma distinta dan null, sin lanzar', async () => {
    const { sesion, ctl } = preparar();
    for (const [cuerpo, status] of [
      [{ codigo: 'x' }, 403],
      [{ codigo: 'x' }, 404],
      [{ empresa: { id: 'e' } }, 200],
    ] as const) {
      const p = sesion.contextoDeSesion();
      ctl.expectOne(`${API}/core/sesiones/contexto`).flush(cuerpo, { status, statusText: 'x' });
      expect(await p).toBeNull();
    }
  });
});
