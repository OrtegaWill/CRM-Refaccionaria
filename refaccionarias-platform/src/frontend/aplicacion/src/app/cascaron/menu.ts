import {
  LucideIconInput,
  LucideBookOpen,
  LucideClipboardList,
  LucideBoxes,
  LucideChartColumn,
  LucideCreditCard,
  LucidePackageCheck,
  LucideReceipt,
  LucideShieldCheck,
  LucideShoppingCart,
  LucideUsers,
  LucideWallet,
  LucideWrench,
} from '@lucide/angular';
import { DATOS_SECCIONES, DatosSeccion } from './secciones';

export interface SeccionMenu extends DatosSeccion {
  readonly icono: LucideIconInput;
  /** El título con guiones blandos donde una palabra larga puede partirse: no depende del diccionario del navegador. */
  readonly rotulo: string;
}

/** «Administra-ción» cabe en dos renglones del riel; sin guion, el navegador la cortaba a media sílaba (IT-035, H7). */
const GUIONES_BLANDOS: Readonly<Record<string, string>> = {
  administracion: 'Admi\u00ADnis\u00ADtra\u00ADción',
  // En negrita (sección activa) «Existencias» mide más que el riel y se cortaba en «Existencia» y «s» (IT-052, menús por rol).
  existencias: 'Existen\u00ADcias',
  // «Seguimiento» tampoco cabe en un renglón del riel (IT-078).
  seguimiento: 'Segui\u00ADmien\u00ADto',
};

const ICONOS: Readonly<Record<string, LucideIconInput>> = {
  venta: LucideShoppingCart,
  ventas: LucideReceipt,
  existencias: LucideBoxes,
  compras: LucidePackageCheck,
  credito: LucideCreditCard,
  taller: LucideWrench,
  caja: LucideWallet,
  catalogo: LucideBookOpen,
  clientes: LucideUsers,
  seguimiento: LucideClipboardList,
  reportes: LucideChartColumn,
  administracion: LucideShieldCheck,
};

/**
 * Catálogo de secciones del riel (diseno-interfaz.md §6) con su ruta, su icono y el módulo cuyos
 * permisos la habilitan. El servidor decide qué se ve: `GET /core/sesiones/permisos` (IT-014).
 */
export const SECCIONES: readonly SeccionMenu[] = DATOS_SECCIONES.map((s) => ({
  ...s,
  icono: ICONOS[s.id],
  rotulo: GUIONES_BLANDOS[s.id] ?? s.titulo,
}));
