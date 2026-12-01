import {
  LucideIconInput,
  LucideBookOpen,
  LucideBoxes,
  LucideReceipt,
  LucideShieldCheck,
  LucideShoppingCart,
  LucideUsers,
  LucideWallet,
  LucideWrench,
} from '@lucide/angular';

export interface SeccionMenu {
  readonly id: string;
  readonly titulo: string;
  readonly ruta: string;
  readonly icono: LucideIconInput;
  /** Prefijo de los permisos del módulo: la sección se ve si el usuario tiene alguno (IT-014). */
  readonly prefijo: string;
}

/**
 * Catálogo de secciones del riel (diseno-interfaz.md §6) con su ruta, su icono y el módulo cuyos
 * permisos la habilitan. El servidor decide qué se ve: `GET /core/sesiones/permisos` (IT-014).
 */
export const SECCIONES: readonly SeccionMenu[] = [
  { id: 'venta', titulo: 'Venta', ruta: '/venta', icono: LucideShoppingCart, prefijo: 'ven.' },
  { id: 'ventas', titulo: 'Ventas', ruta: '/ventas', icono: LucideReceipt, prefijo: 'ven.' },
  {
    id: 'existencias',
    titulo: 'Existencias',
    ruta: '/existencias',
    icono: LucideBoxes,
    prefijo: 'inv.',
  },
  { id: 'taller', titulo: 'Taller', ruta: '/taller', icono: LucideWrench, prefijo: 'tal.' },
  { id: 'caja', titulo: 'Caja', ruta: '/caja', icono: LucideWallet, prefijo: 'pos.' },
  { id: 'catalogo', titulo: 'Catálogo', ruta: '/catalogo', icono: LucideBookOpen, prefijo: 'cat.' },
  { id: 'clientes', titulo: 'Clientes', ruta: '/clientes', icono: LucideUsers, prefijo: 'ter.' },
  {
    id: 'administracion',
    titulo: 'Administración',
    ruta: '/administracion',
    icono: LucideShieldCheck,
    prefijo: 'core.',
  },
];
