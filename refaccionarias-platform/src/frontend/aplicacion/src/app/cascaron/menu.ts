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
import type { Banderas, Entorno } from '@nucleo';

export interface SeccionMenu {
  readonly id: string;
  readonly titulo: string;
  readonly ruta: string;
  readonly icono: LucideIconInput;
  /** Prefijo de los permisos del módulo: la sección se ve si el usuario tiene alguno (IT-014). */
  readonly prefijo: string;
  /** Otros prefijos que también la habilitan, mientras su bandera esté encendida (IT-017). */
  readonly prefijosConBandera?: readonly {
    readonly prefijo: string;
    readonly bandera: keyof Banderas;
  }[];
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
    // Las PCs (SYN) se administran aquí: con la bandera encendida, quien solo tiene
    // `syn.dispositivo.administrar` también entra (IT-017).
    prefijosConBandera: [{ prefijo: 'syn.dispositivo.', bandera: 'pcConParDeClaves' }],
  },
];

/** Los prefijos que habilitan la sección con las banderas del entorno: el propio y los de banderas encendidas. */
export function prefijosDe(seccion: SeccionMenu, entorno: Pick<Entorno, 'banderas'>): string[] {
  return [
    seccion.prefijo,
    ...(seccion.prefijosConBandera ?? [])
      .filter((p) => entorno.banderas?.[p.bandera] === true)
      .map((p) => p.prefijo),
  ];
}
