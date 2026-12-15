import { HttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { configuracionDelPortal } from './portal.config';

/** IT-635: el portal arranca solo con su interceptor (mutación 1: con el de la sucursal, esto falla). */
describe('configuración del portal (IT-635)', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [...configuracionDelPortal.providers, provideHttpClientTesting()],
    });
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
      'estado',
      'invitar',
    ]);
  });
});
