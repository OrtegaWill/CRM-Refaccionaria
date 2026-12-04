/** Permisos de FIS que habilitan cada sección (SPEC-FIS-001 §6.1 punto 6). El servidor sigue siendo la autoridad. */
export const PERMISOS_FIS = {
  emisor: 'fis.emisor.administrar',
  claves: 'fis.clave.administrar',
  emitir: 'fis.factura.emitir',
} as const;
