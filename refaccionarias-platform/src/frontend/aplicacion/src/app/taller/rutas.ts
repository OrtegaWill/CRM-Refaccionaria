import { Router, Routes } from '@angular/router';
import { DATOS_SECCIONES, DatosSeccion } from '../cascaron/secciones';
import { coincideConBandera, guardiaDePermiso, guardiaDeSeccion } from '../guardias/guardias';
import type { DatosDeSubseccion } from '../ter-cat/rutas';
import { PERMISOS_TAL } from './permisos';

/**
 * Rutas de «Taller» (IT-389; SPEC-TAL-001 §6.1, punto 8), detrás de la bandera `taller`: apagada, `canMatch` falla y
 * `/taller/...` sigue siendo la pantalla pendiente, sin menú y sin peticiones a `/tal`. Sin permiso, la subsección no
 * aparece y su dirección vuelve a `/taller`, que entra a la primera permitida.
 */
const aSeccion = (router: Router) => router.parseUrl('/taller');

export const SUBSECCIONES_TAL: readonly DatosDeSubseccion[] = [
  { ruta: 'tablero', titulo: 'Tablero', permiso: PERMISOS_TAL.consultarTodas },
  { ruta: 'ordenes', titulo: 'Órdenes', permiso: PERMISOS_TAL.consultar },
  { ruta: 'mis-trabajos', titulo: 'Mis trabajos', permiso: PERMISOS_TAL.actividad },
  { ruta: 'recepcion', titulo: 'Recibir unidad', permiso: PERMISOS_TAL.abrir },
  { ruta: 'surtido', titulo: 'Surtido', permiso: PERMISOS_TAL.entregarRefaccion },
  { ruta: 'tecnicos-bahias', titulo: 'Técnicos y bahías', permiso: PERMISOS_TAL.configurar },
  { ruta: 'configuracion', titulo: 'Configuración', permiso: PERMISOS_TAL.configurar },
];

const seccion = DATOS_SECCIONES.find((s) => s.id === 'taller') as DatosSeccion;

/**
 * Con la bandera apagada, cualquier `/taller/...` sigue siendo la pantalla pendiente de la sección (sin esto, una
 * dirección con subruta no coincidiría con ninguna ruta). Va después de `rutasTaller`: con la bandera encendida no se alcanza.
 */
export const rutaPendienteDeTaller: Routes = [
  {
    matcher: (segmentos) =>
      segmentos.length > 1 && segmentos[0].path === 'taller' ? { consumed: segmentos } : null,
    title: 'Taller',
    loadComponent: () =>
      import('../pantalla-pendiente/pantalla-pendiente').then((m) => m.PantallaPendiente),
    data: { titulo: 'Taller' },
    canActivate: [guardiaDeSeccion(seccion)],
  },
];

export const rutasTaller: Routes = [
  {
    path: 'taller',
    title: 'Taller',
    canMatch: [coincideConBandera('taller')],
    canActivate: [guardiaDeSeccion(seccion)],
    loadComponent: () => import('../ter-cat/seccion').then((m) => m.SeccionConSubsecciones),
    data: { titulo: 'Taller', raiz: '/taller', subsecciones: SUBSECCIONES_TAL },
    children: [
      {
        path: 'tablero',
        title: 'Tablero del taller',
        canActivate: [guardiaDePermiso(PERMISOS_TAL.consultarTodas, 'taller', aSeccion)],
        loadComponent: () => import('./tablero').then((m) => m.Tablero),
      },
      {
        path: 'unidades/:id',
        title: 'Expediente de la unidad',
        canActivate: [guardiaDePermiso(PERMISOS_TAL.consultarTodas, 'taller', aSeccion)],
        loadComponent: () => import('./expediente').then((m) => m.ExpedienteDeUnidad),
      },
      {
        path: 'ordenes',
        title: 'Órdenes',
        canActivate: [guardiaDePermiso(PERMISOS_TAL.consultar, 'taller', aSeccion)],
        loadComponent: () => import('./ordenes').then((m) => m.Ordenes),
      },
      {
        path: 'ordenes/:id',
        title: 'Orden de servicio',
        canActivate: [guardiaDePermiso(PERMISOS_TAL.consultar, 'taller', aSeccion)],
        canDeactivate: [(c: { puedeSalir?: () => Promise<boolean> }) => c.puedeSalir?.() ?? true],
        loadComponent: () => import('./orden-ficha').then((m) => m.OrdenFicha),
      },
      {
        path: 'recepcion',
        title: 'Recibir unidad',
        canActivate: [guardiaDePermiso(PERMISOS_TAL.abrir, 'taller', aSeccion)],
        // Salir con algo pendiente (datos sin abrir o fotografías sin subir) pide confirmación.
        canDeactivate: [(c: { puedeSalir?: () => Promise<boolean> }) => c.puedeSalir?.() ?? true],
        loadComponent: () => import('./recepcion').then((m) => m.Recepcion),
      },
      {
        path: 'surtido',
        title: 'Surtido del taller',
        canActivate: [guardiaDePermiso(PERMISOS_TAL.entregarRefaccion, 'taller', aSeccion)],
        canDeactivate: [(c: { puedeSalir?: () => Promise<boolean> }) => c.puedeSalir?.() ?? true],
        loadComponent: () => import('./surtido').then((m) => m.Surtido),
      },
      {
        path: 'mis-trabajos',
        title: 'Mis trabajos',
        canActivate: [guardiaDePermiso(PERMISOS_TAL.actividad, 'taller', aSeccion)],
        canDeactivate: [(c: { puedeSalir?: () => Promise<boolean> }) => c.puedeSalir?.() ?? true],
        loadComponent: () => import('./mis-trabajos').then((m) => m.MisTrabajos),
      },
      {
        path: 'tecnicos-bahias',
        title: 'Técnicos y bahías',
        canActivate: [guardiaDePermiso(PERMISOS_TAL.configurar, 'taller', aSeccion)],
        canDeactivate: [(c: { puedeSalir?: () => Promise<boolean> }) => c.puedeSalir?.() ?? true],
        loadComponent: () => import('./tecnicos-bahias').then((m) => m.TecnicosBahias),
      },
      {
        path: 'configuracion',
        title: 'Configuración del taller',
        canActivate: [guardiaDePermiso(PERMISOS_TAL.configurar, 'taller', aSeccion)],
        loadComponent: () => import('./configuracion').then((m) => m.Configuracion),
      },
    ],
  },
];
