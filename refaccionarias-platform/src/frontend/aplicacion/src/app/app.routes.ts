import { Router, Routes } from '@angular/router';
import { DATOS_SECCIONES, DatosSeccion } from './cascaron/secciones';
import { guardiaDePermiso, guardiaDeSeccion } from './guardias/guardias';
import { rutasMuestra } from './muestra.rutas';

const SECCION_ADMINISTRACION = DATOS_SECCIONES.find(
  (s) => s.id === 'administracion',
) as DatosSeccion;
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
    loadComponent: () =>
      import('./pantalla-pendiente/pantalla-pendiente').then((m) => m.PantallaPendiente),
    data: { titulo: 'Inicio' },
  },
  {
    path: 'administracion',
    title: 'Administración',
    loadComponent: () => import('./administracion/administracion').then((m) => m.Administracion),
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
  ...DATOS_SECCIONES.filter((s) => s.id !== 'administracion').map((s) => ({
    path: s.ruta.slice(1),
    title: s.titulo,
    loadComponent: () =>
      import('./pantalla-pendiente/pantalla-pendiente').then((m) => m.PantallaPendiente),
    data: { titulo: s.titulo },
    // Cada sección nueva se cierra con los permisos de su módulo (IT-017).
    canActivate: [guardiaDeSeccion(s)],
  })),
  ...rutasMuestra,
];
