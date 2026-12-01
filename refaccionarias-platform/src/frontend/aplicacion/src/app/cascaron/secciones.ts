/**
 * Datos de las secciones del riel SIN iconos: las rutas los usan en el paquete inicial y no deben
 * arrastrar los iconos del riel (IT-016, bundle). Los iconos viven en `menu.ts`.
 */
export interface DatosSeccion {
  readonly id: string;
  readonly titulo: string;
  readonly ruta: string;
  /** Prefijo de los permisos del módulo: la sección se ve si el usuario tiene alguno (IT-014). */
  readonly prefijo: string;
}

export const DATOS_SECCIONES: readonly DatosSeccion[] = [
  { id: 'venta', titulo: 'Venta', ruta: '/venta', prefijo: 'ven.' },
  { id: 'ventas', titulo: 'Ventas', ruta: '/ventas', prefijo: 'ven.' },
  { id: 'existencias', titulo: 'Existencias', ruta: '/existencias', prefijo: 'inv.' },
  { id: 'taller', titulo: 'Taller', ruta: '/taller', prefijo: 'tal.' },
  { id: 'caja', titulo: 'Caja', ruta: '/caja', prefijo: 'pos.' },
  { id: 'catalogo', titulo: 'Catálogo', ruta: '/catalogo', prefijo: 'cat.' },
  { id: 'clientes', titulo: 'Clientes', ruta: '/clientes', prefijo: 'ter.' },
  { id: 'administracion', titulo: 'Administración', ruta: '/administracion', prefijo: 'core.' },
];
