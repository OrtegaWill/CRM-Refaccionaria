import type { Routes } from '@angular/router';
import { guardiaDeCondicion } from '../guardias/guardias';
import { algunoDeRep } from './permisos';

/**
 * Rutas de REP (IT-057): la lista y la pantalla común de cada reporte. Carga diferida. El permiso lo decide el servidor reporte
 * por reporte (`GET /rep`); aquí basta con algún permiso de REP. La bandera `rep` y el menú los agrega la integración
 * (rutas y entorno son de IT-054 hasta que entre a main).
 */
export const rutasReportes: Routes = [
  {
    path: 'reportes',
    title: 'Reportes',
    canActivate: [guardiaDeCondicion(algunoDeRep, undefined, (r) => r.parseUrl('/'))],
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
