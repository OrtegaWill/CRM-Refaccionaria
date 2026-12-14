import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, ParamMap, convertToParamMap, provideRouter } from '@angular/router';
import { ENTORNO, Entorno, interceptorAutorizacion, interceptorSesion } from '@nucleo';
import type { FilaDeSeguimiento, Pendientes, Tarea } from '@nucleo/crm';
import { BehaviorSubject } from 'rxjs';
import { API, TERMINAL_DE_PRUEBA } from '../../pruebas/aplicacion';

/**
 * Ayudas de las pruebas de CRM (IT-061). Datos inventados; los literales de rutas y cuerpos NO salen de los tipos de
 * la aplicación sino de SPEC-CRM-001 §6.1, punto 5, copiados a mano en cada prueba.
 */
export const CRM = `${API}/crm`;

export const permisosCrm = (...nombres: string[]) =>
  nombres.map((permiso) => ({ permiso, limite: null }));
export const REGISTRAR = 'crm.actividad.registrar';
export const TODAS = 'crm.actividad.consultar_todas';

/** Parámetros de la dirección de la ruta activa (`?id=`), vivos: se cambian con `cambiarConsulta` (IT-634). */
let consultaDeRuta: BehaviorSubject<ParamMap> | null = null;

/** Cambia la consulta de la ruta ya montada, como al abrir un aviso estando en la pantalla (IT-634). */
export function cambiarConsulta(consulta: Record<string, string>): void {
  consultaDeRuta?.next(convertToParamMap(consulta));
}

/** Configura el módulo con la ruta activada con `data` (lo que la ruta de la pantalla le da). */
export function configurarCrm(
  data: Record<string, unknown> = {},
  entorno: Partial<Entorno> = {},
  consulta: Record<string, string> = {},
) {
  consultaDeRuta = new BehaviorSubject<ParamMap>(convertToParamMap(consulta));
  TestBed.configureTestingModule({
    providers: [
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
          snapshot: { data, paramMap: new Map(), queryParamMap: convertToParamMap(consulta) },
          queryParamMap: consultaDeRuta,
        },
      },
    ],
  });
  return TestBed.inject(HttpTestingController);
}

export const TAREA: Tarea = {
  id: 'ta-1',
  tercero: { id: 't-1', nombre: 'Ana Pérez' },
  asunto: 'Llamar para confirmar el pedido',
  responsable: { id: 'u-1', nombre: 'Luis Prueba' },
  fechaCompromiso: '2026-12-10',
  estado: 'abierta',
  vencimiento: 'porVencer',
  resultado: null,
  cerradaEn: null,
  cerradaPor: null,
  origen: 'manual',
  relacionado: { tipo: 'ven.cotizacion', id: 'c-9', folio: 'COT-000009' },
  creadaPor: { id: 'u-1', nombre: 'Luis Prueba' },
  creadaEn: '2026-12-01T10:00:00-06:00',
  version: 3,
};

export const FILA: FilaDeSeguimiento = {
  tipo: 'ven.cotizacion',
  id: 'c-9',
  folio: 'COT-000009',
  tercero: { id: 't-1', nombre: 'Ana Pérez' },
  responsable: { id: 'u-1', nombre: 'Luis Prueba' },
  importe: 1250.5,
  moneda: 'MXN',
  vigenteHasta: '2026-12-04',
  estado: 'abierta',
  porVencer: true,
  ultimaInteraccion: null,
  tareaAbierta: null,
};

export const pag = (datos: object[], total = datos.length) => ({
  datos,
  pagina: 1,
  tamano: 50,
  total,
});

export const PENDIENTES: Pendientes = {
  fecha: '2026-12-03',
  vencidas: 2,
  paraHoy: 1,
  porVencer: 4,
  primeras: [TAREA],
  documentos: [{ tipo: 'ven.cotizacion', titulo: 'Cotizaciones', porVencer: 3 }],
};
