import { Routes } from '@angular/router';

/**
 * Versión de desarrollo: registra la página de muestra del Design System en /muestra.
 * Solo la usa la configuración «development» (fileReplacements en angular.json); la compilación
 * de producción usa muestra.rutas.ts, que no la referencia, y por eso no entra en el paquete.
 */
export const rutasMuestra: Routes = [
  {
    path: 'muestra',
    title: 'Muestra del Design System',
    loadComponent: () => import('./muestra/muestra').then((m) => m.Muestra),
  },
];
