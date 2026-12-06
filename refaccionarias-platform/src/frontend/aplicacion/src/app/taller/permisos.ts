/** Permisos de TAL que usan estas pantallas (SPEC-TAL-001 §6.1, punto 2). Ocultar es comodidad; el servidor decide. */
export const PERMISOS_TAL = {
  abrir: 'tal.orden.abrir',
  consultar: 'tal.orden.consultar',
  configurar: 'tal.asignacion.administrar',
} as const;
