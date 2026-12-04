/** Permisos de FIS que habilitan cada sección (SPEC-FIS-001 §6.1 punto 6). El servidor sigue siendo la autoridad. */
export const PERMISOS_FIS = {
  emisor: 'fis.emisor.administrar',
  claves: 'fis.clave.administrar',
  emitir: 'fis.factura.emitir',
  consultar: 'fis.comprobante.consultar',
  global: 'fis.global.emitir',
  cancelar: 'fis.factura.cancelar',
} as const;

/** La pantalla de configuración fiscal se abre con cualquiera de sus dos permisos. */
export const puedeConfigurarFiscal = (permisos: readonly { readonly permiso: string }[]): boolean =>
  permisos.some((p) => p.permiso === PERMISOS_FIS.emisor || p.permiso === PERMISOS_FIS.claves);
