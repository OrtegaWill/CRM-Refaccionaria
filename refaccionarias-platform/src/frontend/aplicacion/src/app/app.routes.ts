import { Router, Routes } from '@angular/router';
import { SECCIONES, SeccionMenu } from './cascaron/menu';
import { guardiaDePermiso, guardiaDeSeccion } from './guardias/guardias';
import { rutasMuestra } from './muestra.rutas';
import { Administracion } from './administracion/administracion';
import { PantallaPendiente } from './pantalla-pendiente/pantalla-pendiente';

const SECCION_ADMINISTRACION = SECCIONES.find((s) => s.id === 'administracion') as SeccionMenu;
/** Sin permiso para una subsección, `/administracion` elige otra o muestra el estado vacío. */
const aAdministracion = (router: Router) => router.parseUrl('/administracion');

/**
 * Inicio y una ruta por sección del riel, todas con la pantalla «pendiente» hasta que llegue la
 * entrega de cada módulo (POS queda fuera de IT-012). Administración es real desde IT-016.
 */
export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    title: 'Inicio',
    component: PantallaPendiente,
    data: { titulo: 'Inicio' },
  },
  {
    path: 'administracion',
    title: 'Administración',
    component: Administracion,
    canActivate: [guardiaDeSeccion(SECCION_ADMINISTRACION)],
    children: [
      {
        path: 'usuarios',
        title: 'Usuarios',
        canActivate: [guardiaDePermiso('core.usuario.administrar', undefined, aAdministracion)],
        loadComponent: () => import('./administracion/usuarios/usuarios').then((m) => m.Usuarios),
      },
      {
        path: 'roles',
        title: 'Roles',
        canActivate: [guardiaDePermiso('core.rol.administrar', undefined, aAdministracion)],
        loadComponent: () => import('./administracion/roles/roles').then((m) => m.Roles),
      },
      {
        path: 'sucursales',
        title: 'Sucursales y empresa',
        canActivate: [guardiaDePermiso('core.sucursal.administrar', undefined, aAdministracion)],
        loadComponent: () =>
          import('./administracion/sucursales/sucursales').then((m) => m.Sucursales),
      },
      {
        path: 'pcs',
        title: 'PCs',
        canActivate: [
          guardiaDePermiso('syn.dispositivo.administrar', 'pcConParDeClaves', aAdministracion),
        ],
        loadComponent: () => import('./administracion/pcs/pcs').then((m) => m.Pcs),
      },
    ],
  },
  ...SECCIONES.filter((s) => s.id !== 'administracion').map((s) => ({
    path: s.ruta.slice(1),
    title: s.titulo,
    component: PantallaPendiente,
    data: { titulo: s.titulo },
    // Cada sección nueva se cierra con los permisos de su módulo (IT-017).
    canActivate: [guardiaDeSeccion(s)],
  })),
  ...rutasMuestra,
];
