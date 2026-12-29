import { inject } from '@angular/core';
import { ActivatedRouteSnapshot, CanActivateFn, Router, Routes, UrlTree } from '@angular/router';
import { AceptarInvitacion } from './pantallas/aceptar-invitacion';
import { CodigosDeRecuperacion } from './pantallas/codigos-recuperacion';
import { EntrarAlPortal } from './pantallas/entrar';
import { MarcoDelPortal } from './pantallas/marco-del-portal';
import { MisSesionesDelPortal } from './pantallas/mis-sesiones';
import { SegundoFactorDelPortal } from './pantallas/segundo-factor';
import type { NivelDelPortal } from './portal.tipos';
import { SesionDelPortal } from './sesion-del-portal';

/** La dirección hermana `destino`, relativa al marco del portal (sea cual sea donde se monte). */
function hermana(ruta: ActivatedRouteSnapshot, destino: string): UrlTree {
  const base = ruta.pathFromRoot.slice(0, -1).flatMap((r) => r.url.map((s) => s.path));
  return inject(Router).createUrlTree(['/', ...base, destino]);
}

/**
 * Una pantalla solo se muestra con el nivel de sesión que pide (SPEC-SYN-003 §8.3): con solo la contraseña no hay
 * pantalla de sesión completa; sin sesión, a entrar.
 */
export function guardiaDelPortal(nivel: Exclude<NivelDelPortal, 'fuera'>): CanActivateFn {
  return (ruta) => {
    const actual = inject(SesionDelPortal).nivel();
    if (actual === nivel) return true;
    if (actual === 'fuera') return hermana(ruta, 'entrar');
    return hermana(ruta, actual === 'contrasena' ? 'segundo-factor' : 'sesiones');
  };
}

/** Rutas del portal para el montaje posterior (aplicación aparte; ficha siguiente con `angular.json`). */
export const rutasDelPortal: Routes = [
  {
    path: '',
    component: MarcoDelPortal,
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'entrar' },
      { path: 'entrar', component: EntrarAlPortal, title: 'Entrar al portal' },
      { path: 'invitacion', component: AceptarInvitacion, title: 'Aceptar invitación' },
      {
        path: 'segundo-factor',
        component: SegundoFactorDelPortal,
        canActivate: [guardiaDelPortal('contrasena')],
        title: 'Segundo factor',
      },
      {
        path: 'sesiones',
        component: MisSesionesDelPortal,
        canActivate: [guardiaDelPortal('completa')],
        title: 'Mis sesiones',
      },
      {
        path: 'codigos',
        component: CodigosDeRecuperacion,
        canActivate: [guardiaDelPortal('completa')],
        title: 'Códigos de recuperación',
      },
      // Administración (IT-644): carga diferida y solo con la sesión completa (§8.3).
      {
        path: 'empresas',
        loadComponent: () => import('./pantallas/empresas').then((m) => m.EmpresasDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Empresas',
      },
      {
        path: 'sucursales',
        loadComponent: () => import('./pantallas/sucursales').then((m) => m.SucursalesDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Sucursales',
      },
      {
        path: 'politica-de-precios',
        loadComponent: () =>
          import('./pantallas/politica-de-precios').then((m) => m.PoliticaDePreciosDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Política de precios',
      },
      {
        path: 'estado',
        loadComponent: () =>
          import('./pantallas/estado-de-sucursales').then((m) => m.EstadoDeSucursalesDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Estado de las sucursales',
      },
      {
        path: 'revisiones',
        loadComponent: () => import('./pantallas/revisiones').then((m) => m.RevisionesDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Cola de revisión',
      },
      {
        path: 'altas-urgentes',
        loadComponent: () =>
          import('./pantallas/altas-urgentes').then((m) => m.AltasUrgentesDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Altas urgentes',
      },
      {
        path: 'auditoria',
        loadComponent: () => import('./pantallas/auditoria').then((m) => m.AuditoriaDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Auditoría',
      },
      // Existencia en red (IT-744): solo lectura, carga diferida y sesión completa (§8.3).
      {
        path: 'existencias',
        loadComponent: () => import('./pantallas/existencias').then((m) => m.ExistenciasDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Existencia en red',
      },
      {
        path: 'pcs-y-ordenes',
        loadComponent: () =>
          import('./pantallas/pcs-y-ordenes').then((m) => m.PcsYOrdenesDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'PCs y órdenes',
      },
      {
        path: 'emergencia',
        loadComponent: () => import('./pantallas/emergencia').then((m) => m.EmergenciaDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Emergencia',
      },
      {
        path: 'versiones',
        loadComponent: () => import('./pantallas/versiones').then((m) => m.VersionesDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Versiones',
      },
      {
        path: 'invitar',
        loadComponent: () => import('./pantallas/invitar').then((m) => m.InvitarAlPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Invitar administrador',
      },
      // Invitaciones y factores (IT-915): carga diferida y sesión completa (§8.3).
      {
        path: 'invitaciones',
        loadComponent: () =>
          import('./pantallas/invitaciones').then((m) => m.InvitacionesDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Invitaciones',
      },
      {
        path: 'factores',
        loadComponent: () => import('./pantallas/mis-factores').then((m) => m.MisFactoresDelPortal),
        canActivate: [guardiaDelPortal('completa')],
        title: 'Mis factores',
      },
    ],
  },
];
