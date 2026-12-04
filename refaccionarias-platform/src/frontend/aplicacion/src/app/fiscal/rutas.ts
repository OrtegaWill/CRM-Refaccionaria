import type { Routes } from '@angular/router';
import { coincideConBandera, guardiaDeCondicion } from '../guardias/guardias';
import { puedeConfigurarFiscal } from './permisos';

/**
 * Subrutas de Administración de FIS (IT-073; SPEC-FIS-001 §6.1 punto 17), detrás de la bandera `fis`: apagada, `canMatch`
 * falla y la ruta no existe. Sin permiso de emisor ni de claves se vuelve a `/administracion`. Carga diferida.
 */
export const rutasFiscalDeAdministracion: Routes = [
  {
    path: 'fiscal',
    title: 'Configuración fiscal',
    canMatch: [coincideConBandera('fis')],
    canActivate: [
      guardiaDeCondicion(puedeConfigurarFiscal, 'fis', (r) => r.parseUrl('/administracion')),
    ],
    loadComponent: () => import('./configuracion-fiscal').then((m) => m.ConfiguracionFiscal),
  },
];
