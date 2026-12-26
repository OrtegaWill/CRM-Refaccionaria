import { HttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ApplicationInitStatus } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { SesionDelPortal } from '@portal';
import { configuracionDelPortal } from './portal.config';

const ACTUAL = '/api/v1/portal/sesiones/actual';

/** IT-635: el portal arranca solo con su interceptor (mutación 1: con el de la sucursal, esto falla). */
describe('configuración del portal (IT-635)', () => {
  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [...configuracionDelPortal.providers, provideHttpClientTesting()],
    });
    TestBed.inject(HttpTestingController)
      .expectOne(ACTUAL)
      .flush({ codigo: 'portal.sesion.requerida' }, { status: 401, statusText: 'x' });
    await TestBed.inject(ApplicationInitStatus).donePromise;
  });

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('una petición al portal lleva credenciales y nada de la sesión de la sucursal', () => {
    TestBed.inject(HttpClient).get('/api/v1/portal/yo/sesiones').subscribe();
    const peticion = TestBed.inject(HttpTestingController).expectOne('/api/v1/portal/yo/sesiones');
    expect(peticion.request.withCredentials).toBe(true);
    expect(peticion.request.headers.keys()).toEqual([]);
    peticion.flush({ elementos: [] });
  });

  it('una petición fuera del portal sale sin tocar', () => {
    TestBed.inject(HttpClient).get('/api/v1/core/salud').subscribe();
    const peticion = TestBed.inject(HttpTestingController).expectOne('/api/v1/core/salud');
    expect(peticion.request.withCredentials).toBe(false);
    expect(peticion.request.headers.keys()).toEqual([]);
    peticion.flush({});
  });

  it('monta las pantallas del portal en la raíz', () => {
    const rutas = TestBed.inject(Router).config;
    const hijas = (rutas[0]?.children ?? []).map((r) => r.path);
    expect(rutas[0]?.path).toBe('');
    expect(hijas).toEqual([
      '',
      'entrar',
      'invitacion',
      'segundo-factor',
      'sesiones',
      'codigos',
      'empresas',
      'sucursales',
      'politica-de-precios',
      'estado',
      'revisiones',
      'altas-urgentes',
      'auditoria',
      'existencias',
      'pcs-y-ordenes',
      'emergencia',
      'versiones',
      'invitar',
      'invitaciones',
      'factores',
    ]);
  });
});

/** IT-645: al arrancar se recupera la sesión de la cookie antes de la primera navegación. */
describe('arranque del portal con la sesión de la cookie (IT-645)', () => {
  async function arrancar(responder: (p: ReturnType<HttpTestingController['expectOne']>) => void) {
    localStorage.clear();
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [...configuracionDelPortal.providers, provideHttpClientTesting()],
    });
    const peticion = TestBed.inject(HttpTestingController).expectOne(ACTUAL);
    expect(peticion.request.method).toBe('GET');
    expect(peticion.request.withCredentials).toBe(true);
    responder(peticion);
    await TestBed.inject(ApplicationInitStatus).donePromise;
    return { sesion: TestBed.inject(SesionDelPortal), router: TestBed.inject(Router) };
  }

  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('mutación 6: recargar con sesión completa en «sesiones» se queda en «sesiones»', async () => {
    const { sesion, router } = await arrancar((p) =>
      p.flush({ marca: 'marca-recuperada', nivel: 'completa', venceEn: '2026-12-14T20:00:00Z' }),
    );
    expect(sesion.nivel()).toBe('completa');
    expect(sesion.marca()).toBe('marca-recuperada');
    expect(await router.navigateByUrl('/sesiones')).toBe(true);
    expect(router.url).toBe('/sesiones');
  });

  it('con la sola contraseña vuelve al segundo factor, no a entrar', async () => {
    const { sesion, router } = await arrancar((p) =>
      p.flush({ marca: 'marca-a-medias', nivel: 'contrasena', venceEn: '2026-12-14T20:00:00Z' }),
    );
    expect(sesion.nivel()).toBe('contrasena');
    await router.navigateByUrl('/sesiones');
    expect(router.url).toBe('/segundo-factor');
  });

  it('mutación 5: la marca no termina en el almacenamiento ni en la dirección', async () => {
    const { router } = await arrancar((p) =>
      p.flush({
        marca: 'marca-que-no-se-guarda',
        nivel: 'completa',
        venceEn: '2026-12-14T20:00:00Z',
      }),
    );
    await router.navigateByUrl('/sesiones');
    const guardado = JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage });
    expect(guardado).not.toContain('marca-que-no-se-guarda');
    expect(localStorage.length + sessionStorage.length).toBe(0);
    expect(router.url).not.toContain('marca-que-no-se-guarda');
  });

  it('mutación 7: la primera visita sin sesión queda fuera y sin «tu sesión terminó»', async () => {
    const { sesion, router } = await arrancar((p) =>
      p.flush({ codigo: 'portal.sesion.requerida' }, { status: 401, statusText: 'x' }),
    );
    expect(sesion.nivel()).toBe('fuera');
    expect(sesion.motivo()).toBeNull();
    expect(sesion.redireccion()).toBeNull();
    await router.navigateByUrl('/sesiones');
    expect(router.url).toBe('/entrar');
  });

  it('sin red también queda fuera, sin aviso', async () => {
    const { sesion } = await arrancar((p) => p.error(new ProgressEvent('error')));
    expect(sesion.nivel()).toBe('fuera');
    expect(sesion.motivo()).toBeNull();
  });
});
