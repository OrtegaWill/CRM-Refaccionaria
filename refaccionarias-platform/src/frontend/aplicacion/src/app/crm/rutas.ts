import { Router, Routes } from '@angular/router';
import { guardiaDePermiso } from '../guardias/guardias';
import type { DatosDeSubseccion } from '../ter-cat/rutas';
import { PERMISOS_CRM } from './permisos';

/**
 * Rutas de «Seguimiento» (IT-061, parte 1; SPEC-CRM-001 §6.1, puntos 10 y 11), listas para importarse. La parte 2 las
 * cuelga de `app.routes.ts` así, detrás de la bandera `crm` (apagada):
 *
 *   { path: 'seguimiento', canMatch: [coincideConBandera('crm')], canActivate: [guardiaDeSeccion(seccion('seguimiento'))],
 *     loadComponent: () => import('./ter-cat/seccion').then(m => m.SeccionConSubsecciones),
 *     data: { titulo: 'Seguimiento', raiz: '/seguimiento', subsecciones: SUBSECCIONES_CRM }, children: HIJAS_CRM }
 *
 * Aquí las guardias de cada subsección usan solo el permiso; la bandera la pone el padre. Sin permiso se vuelve a
 * `/seguimiento`, que entra a la primera subsección permitida o, si no hay ninguna, al inicio.
 */
const aSeccion = (router: Router) => router.parseUrl('/seguimiento');

const conCualquiera = (permisos: readonly { permiso: string }[]) =>
  permisos.some(
    (p) => p.permiso === PERMISOS_CRM.registrar || p.permiso === PERMISOS_CRM.consultarTodas,
  );
const conTodas = (permisos: readonly { permiso: string }[]) =>
  permisos.some((p) => p.permiso === PERMISOS_CRM.consultarTodas);

/** Subsecciones del menú de «Seguimiento». «Cotizaciones» muestra el estado vacío si no hay fuentes. */
export const SUBSECCIONES_CRM: readonly DatosDeSubseccion[] = [
  {
    ruta: 'tareas',
    titulo: 'Mis tareas',
    permiso: PERMISOS_CRM.registrar,
    condicion: conCualquiera,
  },
  {
    ruta: 'cotizaciones',
    titulo: 'Cotizaciones',
    permiso: PERMISOS_CRM.registrar,
    condicion: conCualquiera,
  },
  { ruta: 'equipo', titulo: 'Equipo', permiso: PERMISOS_CRM.consultarTodas, condicion: conTodas },
  {
    ruta: 'indicadores',
    titulo: 'Indicadores',
    permiso: PERMISOS_CRM.consultarTodas,
    condicion: conTodas,
  },
];

// `guardiaDePermiso` pide un permiso exacto; «cualquiera de los dos» se resuelve en la pantalla (sin permiso muestra
// el estado «sin permiso») y en el servidor. Las de «todas» sí tienen su guardia exacta.
export const HIJAS_CRM: Routes = [
  {
    path: 'tareas',
    title: 'Mis tareas',
    data: { alcance: 'mias' },
    loadComponent: () => import('./tareas').then((m) => m.Tareas),
  },
  {
    path: 'cotizaciones',
    title: 'Cotizaciones',
    loadComponent: () => import('./cotizaciones').then((m) => m.Cotizaciones),
  },
  {
    path: 'equipo',
    title: 'Equipo',
    data: { alcance: 'equipo' },
    canActivate: [guardiaDePermiso(PERMISOS_CRM.consultarTodas, undefined, aSeccion)],
    loadComponent: () => import('./tareas').then((m) => m.Tareas),
  },
  {
    path: 'indicadores',
    title: 'Indicadores',
    canActivate: [guardiaDePermiso(PERMISOS_CRM.consultarTodas, undefined, aSeccion)],
    loadComponent: () => import('./indicadores').then((m) => m.Indicadores),
  },
];
