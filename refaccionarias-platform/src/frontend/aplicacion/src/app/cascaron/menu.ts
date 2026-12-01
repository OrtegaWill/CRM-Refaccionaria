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

import { DATOS_SECCIONES, DatosSeccion } from './secciones';

export interface SeccionMenu extends DatosSeccion {
  readonly icono: LucideIconInput;
}

const ICONOS: Readonly<Record<string, LucideIconInput>> = {
  venta: LucideShoppingCart,
  ventas: LucideReceipt,
  existencias: LucideBoxes,
  taller: LucideWrench,
  caja: LucideWallet,
  catalogo: LucideBookOpen,
  clientes: LucideUsers,
  administracion: LucideShieldCheck,
};

/**
 * Catálogo de secciones del riel (diseno-interfaz.md §6) con su ruta, su icono y el módulo cuyos
 * permisos la habilitan. El servidor decide qué se ve: `GET /core/sesiones/permisos` (IT-014).
 */
export const SECCIONES: readonly SeccionMenu[] = DATOS_SECCIONES.map((s) => ({
  ...s,
  icono: ICONOS[s.id],
}));
