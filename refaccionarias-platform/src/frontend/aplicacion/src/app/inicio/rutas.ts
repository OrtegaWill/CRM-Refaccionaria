import type { Route } from '@angular/router';
import { coincideConBandera } from '../guardias/guardias';

/**
 * Inicio con «Mis pendientes» (IT-061; SPEC-CRM-001 §6.1, punto 10). Con la bandera `crm` apagada no coincide y sigue la
 * pantalla pendiente de siempre. Encendida, `Inicio` pinta lo mismo y, si la sesión tiene permiso de CRM, el panel.
 */
export const rutaInicioCrm: Route = {
  path: '',
  pathMatch: 'full',
  title: 'Inicio',
  canMatch: [coincideConBandera('crm')],
  loadComponent: () => import('./inicio').then((m) => m.Inicio),
  data: { titulo: 'Inicio' },
};
