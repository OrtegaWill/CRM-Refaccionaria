import {
  LucideIconInput,
  LucideBookOpen,
  LucideBoxes,
  LucideReceipt,
  LucideShoppingCart,
  LucideUsers,
  LucideWallet,
  LucideWrench,
} from '@lucide/angular';

/**
 * PENDIENTE (IT-011): el menú debe salir de `GET /core/sesiones/permisos`, que construye IT-011.
 * Mientras no exista (ni su forma de respuesta en el catálogo de API), el riel muestra estas
 * secciones fijas: las del riel del POS de diseno-interfaz.md §6. Cuando exista, esta lista pasa a
 * ser el catálogo de rutas e iconos y el servidor decide cuáles se ven.
 */
export const MENU_ESTATICO_PENDIENTE_DE_PERMISOS = true;

export interface SeccionMenu {
  readonly id: string;
  readonly titulo: string;
  readonly ruta: string;
  readonly icono: LucideIconInput;
}

export const SECCIONES: readonly SeccionMenu[] = [
  { id: 'venta', titulo: 'Venta', ruta: '/venta', icono: LucideShoppingCart },
  { id: 'ventas', titulo: 'Ventas', ruta: '/ventas', icono: LucideReceipt },
  { id: 'existencias', titulo: 'Existencias', ruta: '/existencias', icono: LucideBoxes },
  { id: 'taller', titulo: 'Taller', ruta: '/taller', icono: LucideWrench },
  { id: 'caja', titulo: 'Caja', ruta: '/caja', icono: LucideWallet },
  { id: 'catalogo', titulo: 'Catálogo', ruta: '/catalogo', icono: LucideBookOpen },
  { id: 'clientes', titulo: 'Clientes', ruta: '/clientes', icono: LucideUsers },
];
