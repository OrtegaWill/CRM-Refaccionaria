import { Routes } from '@angular/router';
import { DATOS_SECCIONES } from './cascaron/secciones';
import { rutasMuestra } from './muestra.rutas';

/**
 * Inicio y una ruta por sección del riel, todas con la pantalla «pendiente» hasta que llegue la
 * entrega de cada módulo (POS queda fuera de IT-012). Administración es real desde IT-016.
 */
export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'Inicio',
    loadComponent: () =>
      import('./pantalla-pendiente/pantalla-pendiente').then((m) => m.PantallaPendiente),
    data: { titulo: 'Inicio' },
  },
  {
    path: 'administracion',
    title: 'Administración',
    loadComponent: () => import('./administracion/administracion').then((m) => m.Administracion),
    children: [
      {
        path: 'usuarios',
        title: 'Usuarios',
        loadComponent: () => import('./administracion/usuarios/usuarios').then((m) => m.Usuarios),
      },
      {
        path: 'roles',
        title: 'Roles',
        loadComponent: () => import('./administracion/roles/roles').then((m) => m.Roles),
      },
      {
        path: 'sucursales',
        title: 'Sucursales y empresa',
        loadComponent: () =>
          import('./administracion/sucursales/sucursales').then((m) => m.Sucursales),
      },
    ],
  },
  ...DATOS_SECCIONES.filter((s) => s.id !== 'administracion').map((s) => ({
    path: s.ruta.slice(1),
    title: s.titulo,
    loadComponent: () =>
      import('./pantalla-pendiente/pantalla-pendiente').then((m) => m.PantallaPendiente),
    data: { titulo: s.titulo },
  })),
  ...rutasMuestra,
];
