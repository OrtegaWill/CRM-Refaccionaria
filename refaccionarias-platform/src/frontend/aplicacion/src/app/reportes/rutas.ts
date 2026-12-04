import type { Routes } from '@angular/router';
import { coincideConBandera, guardiaDeCondicion } from '../guardias/guardias';
import { algunoDeRep } from './permisos';

/**
 * Rutas de REP (IT-057): la lista y la pantalla común de cada reporte. Carga diferida. El permiso lo decide el servidor reporte
 * por reporte (`GET /rep`); aquí basta con algún permiso de REP. Detrás de la bandera `rep`: apagada, no hay
 * ruta (ni menú ni petición a `/rep`).
 */
export const rutasReportes: Routes = [
  {
    path: 'reportes',
    title: 'Reportes',
    canMatch: [coincideConBandera('rep')],
    canActivate: [guardiaDeCondicion(algunoDeRep, 'rep', (r) => r.parseUrl('/'))],
    children: [
      { path: '', loadComponent: () => import('./lista-reportes').then((m) => m.ListaReportes) },
      {
        path: ':reporte',
        title: 'Reporte',
        loadComponent: () => import('./reporte').then((m) => m.Reporte),
      },
    ],
  },
];
