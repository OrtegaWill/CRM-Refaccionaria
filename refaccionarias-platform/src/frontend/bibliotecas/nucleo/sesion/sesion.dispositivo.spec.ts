import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NotificacionServicio } from '@ui';
import { ENTORNO, Entorno } from '../configuracion/entorno';
import { ALMACEN_IDENTIDAD, AlmacenIdentidad, IdentidadPc } from '../dispositivo/almacen-identidad';
import { deBase64Url, exportarPublica, generarPar } from '../dispositivo/claves';
import { DispositivoServicio } from '../dispositivo/dispositivo.servicio';
import { MENSAJE_TERMINAL } from './mensajes';
import { interceptorSesion } from './sesion.interceptor';
import { SesionServicio } from './sesion.servicio';

const API = '/api/v1';
const PC = 'pc-de-prueba-1';

function tokens(n: number) {
  return {
    tipoToken: 'Bearer',
    tokenAcceso: `acceso-${n}`,
    accesoVenceEn: new Date(Date.now() + 15 * 60_000).toISOString(),
    tokenRenovacion: `renovacion-${n}`,
    renovacionVenceEn: new Date(Date.now() + 12 * 3_600_000).toISOString(),
  };
}
const inicio = (n = 1) => ({
  sesionId: 's1',
  usuarioId: 'u1',
  sucursalId: 'suc1',
  debeCambiarContrasena: false,
  tokens: tokens(n),
});

let contador = 0;
/** Desafío distinto en cada petición, de 32 bytes en base64url. */
const desafioNuevo = () => {
  contador++;
  return btoa(String(contador).padStart(32, 'd')).replace(/=+$/, '');
};

async function preparar(entorno: Partial<Entorno> = {}) {
  const par = await generarPar();
  const almacen: AlmacenIdentidad = {
    leer: async (): Promise<IdentidadPc> => ({
      dispositivoId: PC,
      par,
      sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
      tipo: 'caja',
    }),
    guardar: async () => undefined,
    borrar: async () => undefined,
  };
  TestBed.configureTestingModule({
    providers: [
      {
        provide: ENTORNO,
        useValue: {
          urlApi: API,
          tokenTerminal: 'token-que-ya-no-se-usa-000000000000',
          banderas: { pcConParDeClaves: true },
          ...entorno,
        },
      },
      { provide: ALMACEN_IDENTIDAD, useValue: almacen },
      { provide: NotificacionServicio, useValue: { mostrar: vi.fn() } },
      provideHttpClient(withInterceptors([interceptorSesion])),
      provideHttpClientTesting(),
    ],
  });
  const dispositivo = TestBed.inject(DispositivoServicio);
  await dispositivo.cargar();
  return {
    par,
    dispositivo,
    sesion: TestBed.inject(SesionServicio),
    http: TestBed.inject(HttpClient),
    ctl: TestBed.inject(HttpTestingController),
  };
}

/** La petición llega después de firmar: se espera a que exista. */
async function peticion(ctl: HttpTestingController, url: string) {
  for (let i = 0; i < 400; i++) {
    const m = ctl.match(url);
    if (m.length) return m[0];
    await new Promise<void>((r) => setTimeout(r, 5));
  }
  throw new Error(`No llegó la petición ${url}`);
}

async function verificarFirma(par: CryptoKeyPair, p: { desafio: string; firma: string }) {
  const publica = await crypto.subtle.importKey(
    'jwk',
    await exportarPublica(par),
    { name: 'ECDSA', namedCurve: 'P-256' },
    false,
    ['verify'],
  );
  return crypto.subtle.verify(
    { name: 'ECDSA', hash: 'SHA-256' },
    publica,
    deBase64Url(p.firma),
    new TextEncoder().encode(p.desafio),
  );
}

describe('Sesión con prueba de posesión (IT-017, SPEC-SYN-001 §5 y §6)', () => {
  afterEach(() => TestBed.inject(SesionServicio).cerrarLocal('usuario'));

  describe('criterio 4: inicio de sesión', () => {
    it('IT-017, criterio 4: pide un desafío, lo firma y lo manda con `dispositivo: { id, desafio, firma }`; X-Dispositivo lleva el id', async () => {
      const { sesion, ctl, par } = await preparar();
      const p = sesion.iniciar('ana', 'secreta-123');
      const d = await peticion(ctl, `${API}/syn/desafios`);
      expect(d.request.body).toEqual({ dispositivoId: PC });
      const desafio = desafioNuevo();
      d.flush({ desafio, venceEn: new Date(Date.now() + 60_000).toISOString() });
      const s = await peticion(ctl, `${API}/core/sesiones`);
      const cuerpo = s.request.body as {
        nombreAcceso: string;
        contrasena: string;
        dispositivo: { id: string; desafio: string; firma: string };
      };
      expect(Object.keys(cuerpo).sort()).toEqual(['contrasena', 'dispositivo', 'nombreAcceso']);
      expect(cuerpo.nombreAcceso).toBe('ana');
      expect(cuerpo.contrasena).toBe('secreta-123');
      expect(Object.keys(cuerpo.dispositivo).sort()).toEqual(['desafio', 'firma', 'id']);
      expect(cuerpo.dispositivo.id).toBe(PC);
      expect(cuerpo.dispositivo.desafio).toBe(desafio);
      expect(await verificarFirma(par, cuerpo.dispositivo)).toBe(true);
      expect(s.request.headers.get('X-Dispositivo')).toBe(PC);
      expect(s.request.headers.has('Authorization')).toBe(false);
      s.flush(inicio());
      expect(await p).toEqual({ correcto: true, debeCambiarContrasena: false });
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
    });

    it('un desafío por intento: dos intentos, dos desafíos distintos', async () => {
      const { sesion, ctl } = await preparar();
      const desafios: string[] = [];
      for (let i = 0; i < 2; i++) {
        const p = sesion.iniciar('ana', 'mala');
        const d = await peticion(ctl, `${API}/syn/desafios`);
        const desafio = desafioNuevo();
        desafios.push(desafio);
        d.flush({ desafio, venceEn: 'x' });
        const s = await peticion(ctl, `${API}/core/sesiones`);
        expect((s.request.body as { dispositivo: { desafio: string } }).dispositivo.desafio).toBe(
          desafio,
        );
        s.flush({}, { status: 401, statusText: 'Unauthorized' });
        await p;
      }
      expect(new Set(desafios).size).toBe(2);
    });

    it('el token de terminal de desarrollo ya no viaja con la bandera encendida', async () => {
      const { sesion, ctl } = await preparar();
      const p = sesion.iniciar('ana', 'x');
      const d = await peticion(ctl, `${API}/syn/desafios`);
      expect(d.request.headers.get('X-Dispositivo')).toBe(PC);
      d.flush({ desafio: desafioNuevo(), venceEn: 'x' });
      const s = await peticion(ctl, `${API}/core/sesiones`);
      expect(
        JSON.stringify(s.request.headers.keys().map((k) => s.request.headers.get(k))),
      ).not.toContain('token-que-ya-no-se-usa');
      s.flush({}, { status: 401, statusText: 'x' });
      await p;
    });

    it('DEC-090: 403 al pedir el desafío es PC no autorizada y no manda las credenciales', async () => {
      const { sesion, ctl } = await preparar();
      const p = sesion.iniciar('ana', 'secreta-123');
      (await peticion(ctl, `${API}/syn/desafios`)).flush(
        { codigo: 'core.sesion.dispositivo_no_autorizado' },
        { status: 403, statusText: 'Forbidden' },
      );
      expect(await p).toEqual({ correcto: false, fallo: 'terminal', mensaje: MENSAJE_TERMINAL });
      ctl.expectNone(`${API}/core/sesiones`);
    });

    it('403 de la sesión por firma inválida o desafío vencido: PC no autorizada', async () => {
      const { sesion, ctl } = await preparar();
      const p = sesion.iniciar('ana', 'secreta-123');
      (await peticion(ctl, `${API}/syn/desafios`)).flush({ desafio: desafioNuevo(), venceEn: 'x' });
      (await peticion(ctl, `${API}/core/sesiones`)).flush(
        { codigo: 'core.sesion.dispositivo_no_autorizado' },
        { status: 403, statusText: 'Forbidden' },
      );
      expect(await p).toMatchObject({ correcto: false, fallo: 'terminal' });
    });

    it('sin red al pedir el desafío: error de red y no se manda la contraseña', async () => {
      const { sesion, ctl } = await preparar();
      const p = sesion.iniciar('ana', 'secreta-123');
      (await peticion(ctl, `${API}/syn/desafios`)).error(new ProgressEvent('error'), { status: 0 });
      expect(await p).toMatchObject({ correcto: false, fallo: 'sin-red' });
      ctl.expectNone(`${API}/core/sesiones`);
    });

    it('el 403 del desafío con la pantalla bloqueada o por reautenticar pasa a terminal-no-autorizada (DEC-090)', async () => {
      const { sesion, ctl } = await preparar();
      const p = sesion.iniciar('ana', 'secreta-123');
      (await peticion(ctl, `${API}/syn/desafios`)).flush({ desafio: desafioNuevo(), venceEn: 'x' });
      (await peticion(ctl, `${API}/core/sesiones`)).flush(inicio());
      await p;
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
      sesion.vencer();
      const r = sesion.reautenticar('secreta-123');
      (await peticion(ctl, `${API}/syn/desafios`)).flush(
        { codigo: 'core.sesion.dispositivo_no_autorizado' },
        { status: 403, statusText: 'Forbidden' },
      );
      expect(await r).toMatchObject({ correcto: false, fallo: 'terminal' });
      expect(sesion.estado()).toBe('terminal-no-autorizada');
    });
  });

  describe('criterio 4: renovación y peticiones', () => {
    async function conSesion() {
      const c = await preparar();
      const p = c.sesion.iniciar('ana', 'secreta-123');
      (await peticion(c.ctl, `${API}/syn/desafios`)).flush({
        desafio: desafioNuevo(),
        venceEn: 'x',
      });
      (await peticion(c.ctl, `${API}/core/sesiones`)).flush(inicio(1));
      await p;
      c.ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
      return c;
    }

    it('IT-017, criterio 4: renovar pide un desafío nuevo y manda `{ tokenRenovacion, dispositivo }`', async () => {
      const { sesion, ctl, par } = await conSesion();
      const p = sesion.renovar();
      const d = await peticion(ctl, `${API}/syn/desafios`);
      expect(d.request.headers.has('Authorization')).toBe(false);
      const desafio = desafioNuevo();
      d.flush({ desafio, venceEn: 'x' });
      const r = await peticion(ctl, `${API}/core/sesiones/renovar`);
      const cuerpo = r.request.body as {
        tokenRenovacion: string;
        dispositivo: { id: string; desafio: string; firma: string };
      };
      expect(Object.keys(cuerpo).sort()).toEqual(['dispositivo', 'tokenRenovacion']);
      expect(cuerpo.tokenRenovacion).toBe('renovacion-1');
      expect(cuerpo.dispositivo.id).toBe(PC);
      expect(cuerpo.dispositivo.desafio).toBe(desafio);
      expect(await verificarFirma(par, cuerpo.dispositivo)).toBe(true);
      expect(r.request.headers.get('X-Dispositivo')).toBe(PC);
      r.flush(tokens(2));
      expect(await p).toBe('renovada');
    });

    it('DEC-090: 403 al pedir el desafío de la renovación revoca la terminal sin descartar la pantalla', async () => {
      const { sesion, ctl } = await conSesion();
      const p = sesion.renovar();
      (await peticion(ctl, `${API}/syn/desafios`)).flush(
        { codigo: 'core.sesion.dispositivo_no_autorizado' },
        { status: 403, statusText: 'Forbidden' },
      );
      expect(await p).toBe('rechazada');
      expect(sesion.estado()).toBe('terminal-no-autorizada');
      ctl.expectNone(`${API}/core/sesiones/renovar`);
    });

    it('sin red al pedir el desafío de la renovación: la sesión sigue y se reintenta', async () => {
      const { sesion, ctl } = await conSesion();
      const p = sesion.renovar();
      (await peticion(ctl, `${API}/syn/desafios`)).error(new ProgressEvent('error'), { status: 0 });
      expect(await p).toBe('sin-red');
      expect(sesion.estado()).toBe('activa');
    });

    it('las demás peticiones llevan el id de la PC y el acceso, y el desafío no lleva acceso', async () => {
      const { http, ctl } = await conSesion();
      http.get(`${API}/core/usuarios`).subscribe();
      const r = ctl.expectOne(`${API}/core/usuarios`);
      expect(r.request.headers.get('X-Dispositivo')).toBe(PC);
      expect(r.request.headers.get('Authorization')).toBe('Bearer acceso-1');
      r.flush({});
    });

    it('DEC-090: un 403 de PC no autorizada en una petición lleva a terminal-no-autorizada', async () => {
      const { sesion, http, ctl } = await conSesion();
      http.get(`${API}/core/usuarios`).subscribe({ error: () => undefined });
      ctl
        .expectOne(`${API}/core/usuarios`)
        .flush(
          { codigo: 'core.sesion.dispositivo_no_autorizado' },
          { status: 403, statusText: 'Forbidden' },
        );
      expect(sesion.estado()).toBe('terminal-no-autorizada');
    });
  });

  describe('motivo del 403 (SPEC-SYN-001 §5, precisiones del contrato)', () => {
    const cuerpo = (motivo: string) => ({
      codigo: 'core.sesion.dispositivo_no_autorizado',
      motivo,
    });

    for (const motivo of ['suspendida', 'revocada', 'no-reconocida'] as const) {
      it(`DEC-090: un 403 de petición con motivo ${motivo} lo deja en motivoTerminal`, async () => {
        const { sesion, http, ctl } = await preparar();
        const p = sesion.iniciar('ana', 'x');
        (await peticion(ctl, `${API}/syn/desafios`)).flush({
          desafio: desafioNuevo(),
          venceEn: 'x',
        });
        (await peticion(ctl, `${API}/core/sesiones`)).flush(inicio());
        await p;
        ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
        http.get(`${API}/core/usuarios`).subscribe({ error: () => undefined });
        ctl
          .expectOne(`${API}/core/usuarios`)
          .flush(cuerpo(motivo), { status: 403, statusText: 'Forbidden' });
        expect(sesion.estado()).toBe('terminal-no-autorizada');
        expect(sesion.motivoTerminal()).toBe(motivo);
      });
    }

    it('un motivo desconocido o ausente queda en null', async () => {
      const { sesion, http, ctl } = await preparar();
      const p = sesion.iniciar('ana', 'x');
      (await peticion(ctl, `${API}/syn/desafios`)).flush({ desafio: desafioNuevo(), venceEn: 'x' });
      (await peticion(ctl, `${API}/core/sesiones`)).flush(inicio());
      await p;
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
      http.get(`${API}/core/usuarios`).subscribe({ error: () => undefined });
      ctl
        .expectOne(`${API}/core/usuarios`)
        .flush(cuerpo('inventado'), { status: 403, statusText: 'Forbidden' });
      expect(sesion.motivoTerminal()).toBeNull();
    });

    it('el 403 del desafío al iniciar trae el motivo en el resultado; al renovar, en motivoTerminal', async () => {
      const { sesion, ctl } = await preparar();
      const p = sesion.iniciar('ana', 'x');
      (await peticion(ctl, `${API}/syn/desafios`)).flush(cuerpo('revocada'), {
        status: 403,
        statusText: 'x',
      });
      expect(await p).toMatchObject({ fallo: 'terminal', motivo: 'revocada' });

      const q = sesion.iniciar('ana', 'x');
      (await peticion(ctl, `${API}/syn/desafios`)).flush({ desafio: desafioNuevo(), venceEn: 'x' });
      (await peticion(ctl, `${API}/core/sesiones`)).flush(inicio());
      await q;
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
      const r = sesion.renovar();
      (await peticion(ctl, `${API}/syn/desafios`)).flush(cuerpo('no-reconocida'), {
        status: 403,
        statusText: 'x',
      });
      await r;
      expect(sesion.motivoTerminal()).toBe('no-reconocida');
    });

    it('cerrar la sesión borra el motivo', async () => {
      const { sesion, http, ctl } = await preparar();
      const p = sesion.iniciar('ana', 'x');
      (await peticion(ctl, `${API}/syn/desafios`)).flush({ desafio: desafioNuevo(), venceEn: 'x' });
      (await peticion(ctl, `${API}/core/sesiones`)).flush(inicio());
      await p;
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
      http.get(`${API}/core/usuarios`).subscribe({ error: () => undefined });
      ctl
        .expectOne(`${API}/core/usuarios`)
        .flush(cuerpo('revocada'), { status: 403, statusText: 'Forbidden' });
      sesion.cerrarLocal('usuario');
      expect(sesion.motivoTerminal()).toBeNull();
    });
  });

  describe('criterio 9: con la bandera apagada todo sigue como antes', () => {
    it('el inicio no pide desafío, no manda `dispositivo` y X-Dispositivo lleva el token de desarrollo', async () => {
      const { sesion, ctl } = await preparar({ banderas: { pcConParDeClaves: false } });
      const p = sesion.iniciar('ana', 'secreta-123');
      ctl.expectNone(`${API}/syn/desafios`);
      const s = ctl.expectOne(`${API}/core/sesiones`);
      expect(s.request.body).toEqual({ nombreAcceso: 'ana', contrasena: 'secreta-123' });
      expect(s.request.headers.get('X-Dispositivo')).toBe('token-que-ya-no-se-usa-000000000000');
      s.flush(inicio());
      await p;
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
    });

    it('la renovación manda solo el token de renovación', async () => {
      const { sesion, ctl } = await preparar({ banderas: { pcConParDeClaves: false } });
      const p = sesion.iniciar('ana', 'secreta-123');
      ctl.expectOne(`${API}/core/sesiones`).flush(inicio());
      await p;
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
      void sesion.renovar();
      const r = ctl.expectOne(`${API}/core/sesiones/renovar`);
      expect(r.request.body).toEqual({ tokenRenovacion: 'renovacion-1' });
      r.flush(tokens(2));
    });
  });
});
