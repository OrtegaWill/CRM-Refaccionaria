import { inject } from '@angular/core';
import { ResolveFn, Router, Routes } from '@angular/router';
import { DATOS_SECCIONES, DatosSeccion } from '../cascaron/secciones';
import { coincideConBandera, guardiaDePermiso, guardiaDeSeccion } from '../guardias/guardias';
import type { DatosDeSubseccion } from '../ter-cat/rutas';
import { FuentesCrmServicio } from './fuentes';
import { PERMISOS_CRM, puedeVerElEmbudo } from './permisos';

/**
 * Rutas de «Seguimiento» (IT-061; SPEC-CRM-001 §6.1, puntos 10 y 11), detrás de la bandera `crm`: apagada, `canMatch`
 * falla y la ruta no existe. Aquí las guardias de cada subsección usan solo el permiso; la bandera la pone el padre.
 * Sin permiso se vuelve a `/seguimiento`, que entra a la primera subsección permitida o, si no hay ninguna, muestra el
 * estado vacío.
 */
const aSeccion = (router: Router) => router.parseUrl('/seguimiento');

const conCualquiera = (permisos: readonly { permiso: string }[]) =>
  permisos.some(
    (p) => p.permiso === PERMISOS_CRM.registrar || p.permiso === PERMISOS_CRM.consultarTodas,
  );
const conTodas = (permisos: readonly { permiso: string }[]) =>
  permisos.some((p) => p.permiso === PERMISOS_CRM.consultarTodas);

/** Subsecciones del menú de «Seguimiento». «Cotizaciones» solo aparece si hay fuentes (ver `conFuentes`). */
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
  {
    ruta: 'prospectos',
    titulo: 'Prospectos',
    permiso: PERMISOS_CRM.administrarOportunidades,
  },
  {
    ruta: 'oportunidades',
    titulo: 'Oportunidades',
    permiso: PERMISOS_CRM.administrarOportunidades,
  },
  {
    ruta: 'embudo',
    titulo: 'Embudo',
    permiso: PERMISOS_CRM.administrarOportunidades,
    condicion: puedeVerElEmbudo,
  },
  {
    ruta: 'segmentos',
    titulo: 'Segmentos',
    permiso: PERMISOS_CRM.administrarOportunidades,
  },
  { ruta: 'etapas', titulo: 'Etapas', permiso: PERMISOS_CRM.administrarEtapas },
  { ruta: 'equipo', titulo: 'Equipo', permiso: PERMISOS_CRM.consultarTodas, condicion: conTodas },
  {
    ruta: 'indicadores',
    titulo: 'Indicadores',
    permiso: PERMISOS_CRM.consultarTodas,
    condicion: conTodas,
  },
];

/** Sustituye la lista de la ruta: no detiene la navegación y «Cotizaciones» aparece cuando el servidor lo confirma. */
const conFuentes: ResolveFn<readonly DatosDeSubseccion[]> = () => {
  const fuentes = inject(FuentesCrmServicio);
  void fuentes.consultar();
  return SUBSECCIONES_CRM.map((s) =>
    s.ruta === 'cotizaciones'
      ? { ...s, condicion: (p) => fuentes.mostrar() && conCualquiera(p) }
      : s,
  );
};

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
    path: 'segmentos',
    title: 'Segmentos',
    canActivate: [guardiaDePermiso(PERMISOS_CRM.administrarOportunidades, undefined, aSeccion)],
    loadComponent: () => import('./segmentos').then((m) => m.Segmentos),
  },
  {
    path: 'prospectos',
    title: 'Prospectos',
    loadComponent: () => import('./prospectos').then((m) => m.Prospectos),
  },
  {
    path: 'oportunidades',
    title: 'Oportunidades',
    loadComponent: () => import('./oportunidades').then((m) => m.Oportunidades),
  },
  {
    path: 'embudo',
    title: 'Embudo',
    loadComponent: () => import('./embudo').then((m) => m.EmbudoDeOportunidades),
  },
  {
    path: 'etapas',
    title: 'Etapas',
    canActivate: [guardiaDePermiso(PERMISOS_CRM.administrarEtapas, undefined, aSeccion)],
    loadComponent: () => import('./etapas').then((m) => m.Etapas),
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

const seccion = DATOS_SECCIONES.find((s) => s.id === 'seguimiento') as DatosSeccion;

export const rutasCrm: Routes = [
  {
    path: 'seguimiento',
    title: 'Seguimiento',
    canMatch: [coincideConBandera('crm')],
    canActivate: [guardiaDeSeccion(seccion)],
    loadComponent: () => import('../ter-cat/seccion').then((m) => m.SeccionConSubsecciones),
    data: { titulo: 'Seguimiento', raiz: '/seguimiento' },
    resolve: { subsecciones: conFuentes },
    children: HIJAS_CRM,
  },
];
