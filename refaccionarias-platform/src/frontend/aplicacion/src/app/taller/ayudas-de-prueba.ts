import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import type { Provider } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { ENTORNO, Entorno, interceptorAutorizacion, interceptorSesion } from '@nucleo';
import { API, TERMINAL_DE_PRUEBA } from '../../pruebas/aplicacion';

/** Ayudas de las pruebas de TAL (solo datos ficticios). */
export const TAL = `${API}/tal`;
export const PERMISOS_ABRIR = ['tal.orden.abrir', 'tal.orden.consultar'];
export const permisosTal = (...nombres: string[]) =>
  nombres.map((permiso) => ({ permiso, limite: null }));
export const pag = (datos: object[]) => ({ datos, total: datos.length, pagina: 1, tamano: 50 });

export function configurarTaller(id = 'o-1', extra: Provider[] = []) {
  TestBed.configureTestingModule({
    providers: [
      ...extra,
      provideRouter([]),
      {
        provide: ENTORNO,
        useValue: { urlApi: API, tokenTerminal: TERMINAL_DE_PRUEBA } satisfies Entorno,
      },
      provideHttpClient(withInterceptors([interceptorAutorizacion, interceptorSesion])),
      provideHttpClientTesting(),
      {
        provide: ActivatedRoute,
        useValue: { snapshot: { data: {}, paramMap: new Map([['id', id]]) } },
      },
    ],
  });
  return TestBed.inject(HttpTestingController);
}

export const CLIENTE = {
  id: 'c-1',
  nombre: 'Cliente Ficticio',
  roles: ['cliente'],
  estado: 'activo',
};
export const UNIDAD = {
  id: 'u-1',
  tipoUnidadId: 't-1',
  tipoUnidad: { id: 't-1', nombre: 'Camión' },
  identificador: 'ECO-1',
  descripcion: 'Unidad de prueba',
  medidaUso: 'kilometros',
  lecturaUso: 1000,
  estado: 'activa',
  propietarioActual: { terceroId: 'c-1', nombre: 'Cliente Ficticio', desde: '2026-01-01' },
  version: 1,
};
export const ORDEN = {
  id: 'o-1',
  folio: 'S-000001',
  estado: 'recibida',
  estadoDesde: '2026-12-06T10:00:00Z',
  cliente: { id: 'c-1', nombre: 'Cliente Ficticio' },
  unidad: {
    id: 'u-1',
    identificador: 'ECO-1',
    descripcion: 'Unidad de prueba',
    placa: null,
    numeroSerie: null,
  },
  motivoIngreso: 'Ruido al frenar',
  sintomas: null,
  fechaPrometida: null,
  sinAceptacion: true,
  alertas: [],
  acciones: ['editarRecepcion', 'aceptar', 'cancelar'],
  version: 1,
  creadoEn: '2026-12-06T10:00:00Z',
};
export const RECEPCION = {
  lecturaUso: 1200,
  medidaUso: 'kilometros',
  lecturaMenorNota: null,
  nivelCombustible: '1/2',
  condiciones: 'Golpe leve',
  observaciones: null,
  listaId: null,
  respuestas: [],
  pertenencias: [{ numero: 1, clase: 'pertenencia', descripcion: 'Gato', retirada: false }],
  aceptacionNombre: null,
  aceptacionMomento: null,
  sinAceptacionMotivo: null,
  huella: 'h-1',
  version: 3,
};
