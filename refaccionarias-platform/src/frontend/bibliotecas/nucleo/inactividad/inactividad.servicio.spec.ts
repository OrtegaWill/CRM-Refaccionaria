import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { SesionServicio } from '../sesion/sesion.servicio';
import { InactividadServicio } from './inactividad.servicio';

const MINUTO = 60_000;

function montar(minutos: number) {
  TestBed.configureTestingModule({
    providers: [
      {
        provide: ENTORNO,
        useValue: { urlApi: '/api/v1', tokenTerminal: null, minutosInactividad: minutos },
      },
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });
  TestBed.inject(InactividadServicio);
  return { sesion: TestBed.inject(SesionServicio), ctl: TestBed.inject(HttpTestingController) };
}

async function activar(c: ReturnType<typeof montar>) {
  const p = c.sesion.iniciar('ana', 'x');
  c.ctl.expectOne('/api/v1/core/sesiones').flush({
    sesionId: 's',
    usuarioId: 'u',
    sucursalId: 'x',
    debeCambiarContrasena: false,
    tokens: {
      tipoToken: 'Bearer',
      tokenAcceso: 'a',
      accesoVenceEn: new Date(Date.now() + 60 * MINUTO).toISOString(),
      tokenRenovacion: 'r',
      renovacionVenceEn: new Date(Date.now() + 1200 * MINUTO).toISOString(),
    },
  });
  await p;
  TestBed.tick();
}

describe('InactividadServicio (IT-012, criterio 7; CP-CORE-53)', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    vi.useRealTimers();
  });

  it('pasados los minutos sin actividad, bloquea la pantalla (no cierra la sesión)', async () => {
    const c = montar(5);
    await activar(c);
    await vi.advanceTimersByTimeAsync(5 * MINUTO - 1);
    expect(c.sesion.estado()).toBe('activa');
    await vi.advanceTimersByTimeAsync(1);
    expect(c.sesion.estado()).toBe('bloqueada');
    expect(c.sesion.tokenDeAcceso()).toBe('a');
  });

  for (const evento of ['pointerdown', 'pointermove', 'keydown', 'wheel', 'touchstart']) {
    it(`la actividad (${evento}) reinicia la cuenta`, async () => {
      const c = montar(5);
      await activar(c);
      await vi.advanceTimersByTimeAsync(4 * MINUTO);
      document.body.dispatchEvent(new Event(evento, { bubbles: true }));
      await vi.advanceTimersByTimeAsync(4 * MINUTO);
      expect(c.sesion.estado()).toBe('activa');
      await vi.advanceTimersByTimeAsync(MINUTO);
      expect(c.sesion.estado()).toBe('bloqueada');
    });
  }

  it('sin sesión no cuenta y al cerrar la sesión deja de contar', async () => {
    const c = montar(5);
    await vi.advanceTimersByTimeAsync(60 * MINUTO);
    expect(c.sesion.estado()).toBe('sin-sesion');
    await activar(c);
    c.sesion.cerrarLocal('usuario');
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(60 * MINUTO);
    expect(c.sesion.estado()).toBe('sin-sesion');
  });

  it('bloqueada no vuelve a bloquear ni cuenta la actividad; al desbloquear empieza de nuevo', async () => {
    const c = montar(5);
    await activar(c);
    await vi.advanceTimersByTimeAsync(5 * MINUTO);
    expect(c.sesion.estado()).toBe('bloqueada');
    TestBed.tick();
    const p = c.sesion.desbloquear('x');
    c.ctl.expectOne('/api/v1/core/sesiones').flush({
      sesionId: 's2',
      usuarioId: 'u',
      sucursalId: 'x',
      debeCambiarContrasena: false,
      tokens: {
        tipoToken: 'Bearer',
        tokenAcceso: 'b',
        accesoVenceEn: new Date(Date.now() + 60 * MINUTO).toISOString(),
        tokenRenovacion: 'r2',
        renovacionVenceEn: new Date(Date.now() + 600 * MINUTO).toISOString(),
      },
    });
    await p;
    c.ctl.expectOne((q) => q.method === 'DELETE').flush(null, { status: 204, statusText: 'x' });
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(5 * MINUTO - 1);
    expect(c.sesion.estado()).toBe('activa');
    await vi.advanceTimersByTimeAsync(1);
    expect(c.sesion.estado()).toBe('bloqueada');
  });

  it('con 0 minutos en el entorno, el bloqueo está apagado', async () => {
    const c = montar(0);
    await activar(c);
    await vi.advanceTimersByTimeAsync(600 * MINUTO);
    expect(c.sesion.estado()).toBe('activa');
  });
});
