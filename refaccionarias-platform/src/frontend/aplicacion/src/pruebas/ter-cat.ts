import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Provider } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { ENTORNO, Entorno, interceptorAutorizacion, interceptorSesion } from '@nucleo';
import type { Tercero } from '@nucleo/terceros';
import { API, TERMINAL_DE_PRUEBA } from './aplicacion';

/** Datos de prueba compartidos por las pantallas de TER y CAT (IT-024). Son inventados: ningún dato del negocio. */
export const ANA: Tercero = {
  id: 't-1',
  tipoPersona: 'fisica',
  nombre: 'Ana Pérez',
  nombreComercial: null,
  identificadorFiscal: 'XAXX010101000',
  clasificacionId: null,
  estado: 'activo',
  bloqueadoVentas: false,
  bloqueadoCompras: false,
  esPublicoGeneral: false,
  incompleto: false,
  roles: ['cliente'],
  contactoPrincipal: { id: 'c-1', nombre: 'Ana', telefono: '5551234' },
  version: 3,
  creadoEn: '2026-12-01T10:00:00-06:00',
};

/** Una lista paginada del servidor. */
export const pagina = (datos: object[], tamano = 50) => ({
  datos,
  pagina: 1,
  tamano,
  total: datos.length,
});

/** Permisos de la sesión de prueba a partir de sus nombres. */
export const permisos = (...nombres: string[]) =>
  nombres.map((permiso) => ({ permiso, limite: null }));

/**
 * Como `configurar`, pero con una ruta activada que trae `id` (las fichas leen su `:id` de ahí). Va en esta carpeta
 * porque `configurar` crea el módulo de pruebas y ya no admite cambiar la ruta activada después.
 */
export function configurarConRuta(
  id: string,
  entorno: Partial<Entorno> = {},
  proveedores: Provider[] = [],
) {
  TestBed.configureTestingModule({
    providers: [
      ...proveedores,
      provideRouter([]),
      {
        provide: ENTORNO,
        useValue: { urlApi: API, tokenTerminal: TERMINAL_DE_PRUEBA, ...entorno },
      },
      provideHttpClient(withInterceptors([interceptorAutorizacion, interceptorSesion])),
      provideHttpClientTesting(),
      {
        provide: ActivatedRoute,
        useValue: {
          snapshot: { paramMap: convertToParamMap({ id }) },
          paramMap: of(convertToParamMap({ id })),
        },
      },
    ],
  });
  return TestBed.inject(HttpTestingController);
}
