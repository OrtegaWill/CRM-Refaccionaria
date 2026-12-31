import type { Banderas, Entorno } from '@nucleo/configuracion/entorno';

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
  /**
   * Grupo del riel (diseño 2026-12, distribución del prototipo): 1 venta, ventas y caja; 2 existencias, compras y catálogo;
   * 3 clientes, crédito y seguimiento; 4 taller, reportes y administración. Entre grupos va una línea.
   */
  readonly grupo: 1 | 2 | 3 | 4;
  /** Si se indica, la sección no existe (ni en el riel, ni en «Ir a», ni por su dirección) con esta bandera apagada. */
  readonly bandera?: keyof Banderas;
  /** Otros prefijos que también la habilitan, mientras su bandera esté encendida (IT-017). Sin bandera, el prefijo vale siempre (IT-711). */
  readonly prefijosConBandera?: readonly {
    readonly prefijo: string;
    readonly bandera?: keyof Banderas;
  }[];
}

export const DATOS_SECCIONES: readonly DatosSeccion[] = [
  // Orden y grupos del prototipo de diseño (2026-12).
  { id: 'venta', titulo: 'Venta', ruta: '/venta', prefijo: 'ven.', grupo: 1 },
  {
    id: 'ventas',
    titulo: 'Ventas',
    ruta: '/ventas',
    prefijo: 'ven.',
    grupo: 1,
    prefijosConBandera: [{ prefijo: 'fis.comprobante.', bandera: 'fis' }],
  },
  { id: 'caja', titulo: 'Caja', ruta: '/caja', prefijo: 'pos.', grupo: 1 },
  { id: 'existencias', titulo: 'Existencias', ruta: '/existencias', prefijo: 'inv.', grupo: 2 },
  {
    id: 'compras',
    titulo: 'Compras',
    ruta: '/compras',
    prefijo: 'com.',
    grupo: 2,
    // Los documentos del proveedor también los lee quien solo administra cuentas por pagar (IT-470, IT-472): entra a la sección,
    // pero cada subpantalla conserva su propia condición y las demás siguen pidiendo permiso `com.`.
    prefijosConBandera: [{ prefijo: 'fin.cxp.administrar', bandera: 'com' }],
  },
  { id: 'catalogo', titulo: 'Catálogo', ruta: '/catalogo', prefijo: 'cat.', grupo: 2 },
  { id: 'clientes', titulo: 'Clientes', ruta: '/clientes', prefijo: 'ter.', grupo: 3 },
  { id: 'credito', titulo: 'Crédito', ruta: '/credito', prefijo: 'fin.', grupo: 3 },
  {
    id: 'seguimiento',
    titulo: 'Seguimiento',
    ruta: '/seguimiento',
    prefijo: 'crm.',
    grupo: 3,
    bandera: 'crm',
  },
  { id: 'taller', titulo: 'Taller', ruta: '/taller', prefijo: 'tal.', grupo: 4, bandera: 'taller' },
  {
    id: 'reportes',
    titulo: 'Reportes',
    ruta: '/reportes',
    prefijo: 'rep.',
    grupo: 4,
    bandera: 'rep',
    // `excepciones` lo abre quien solo tiene la bitácora (SPEC-REP-001 §6.1, precisiones).
    prefijosConBandera: [{ prefijo: 'core.bitacora.consultar', bandera: 'rep' }],
  },
  {
    id: 'administracion',
    titulo: 'Administración',
    ruta: '/administracion',
    prefijo: 'core.',
    grupo: 4,
    // Las PCs (SYN) se administran aquí: con la bandera encendida, quien solo tiene
    // `syn.dispositivo.administrar` también entra (IT-017).
    // Con `core002`, quien solo puede autorizar (`*.autorizar`, de cualquier módulo) entra a la bandeja de autorizaciones (IT-020).
    prefijosConBandera: [
      { prefijo: 'syn.dispositivo.', bandera: 'pcConParDeClaves' },
      { prefijo: '*.autorizar', bandera: 'core002' },
      // Con `fis`, quien solo configura la facturación (emisor o claves) también entra (IT-073).
      { prefijo: 'fis.emisor.', bandera: 'fis' },
      { prefijo: 'fis.clave.', bandera: 'fis' },
      // Factura global y cola (IT-120): solo estos dos permisos de FIS; cada subpantalla tiene su guardia.
      { prefijo: 'fis.global.emitir', bandera: 'fis' },
      { prefijo: 'fis.comprobante.consultar', bandera: 'fis' },
      // IT-709/IT-711: versiones en espera, sin bandera como su guardia.
      { prefijo: 'syn.version.confirmar' },
      // IT-1324: saltos de folios de una restauración, sin bandera como su guardia.
      { prefijo: 'syn.salto_folios.solicitar' },
    ],
  },
];

/** El código del módulo de la sección (`cat` en `cat.`): lo que `modulosDeLaPc` lista (IT-029, C4). */
export const moduloDeSeccion = (s: DatosSeccion): string => s.prefijo.replace(/\.$/, '');

/** Los prefijos que habilitan la sección con las banderas del entorno: el propio y los de banderas encendidas. */
export function prefijosDe(seccion: DatosSeccion, entorno: Pick<Entorno, 'banderas'>): string[] {
  if (seccion.bandera && entorno.banderas?.[seccion.bandera] !== true) return [];
  return [
    seccion.prefijo,
    ...(seccion.prefijosConBandera ?? [])
      .filter((p) => p.bandera === undefined || entorno.banderas?.[p.bandera] === true)
      .map((p) => p.prefijo),
  ];
}

/** ¿La bandera de la sección está encendida? Las secciones sin bandera siempre. */
export const seccionHabilitada = (s: DatosSeccion, entorno: Pick<Entorno, 'banderas'>): boolean =>
  !s.bandera || entorno.banderas?.[s.bandera] === true;
