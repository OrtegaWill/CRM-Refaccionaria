/** Permisos de TAL que usan estas pantallas (SPEC-TAL-001 §6.1, punto 2). Ocultar es comodidad; el servidor decide. */
export const PERMISOS_TAL = {
  abrir: 'tal.orden.abrir',
  consultar: 'tal.orden.consultar',
  consultarTodas: 'tal.orden.consultar_todas',
  configurar: 'tal.asignacion.administrar',
  diagnosticar: 'tal.diagnostico.registrar',
  presupuestar: 'tal.presupuesto.elaborar',
  autorizarCliente: 'tal.presupuesto.registrar_autorizacion',
  importes: 'tal.importe.consultar',
  solicitarRefaccion: 'tal.refaccion.solicitar',
  entregarRefaccion: 'tal.refaccion.entregar',
  devolverRefaccion: 'tal.refaccion.devolver',
  cancelar: 'tal.orden.cancelar',
  actividad: 'tal.actividad.registrar',
  cerrar: 'tal.orden.cerrar',
  garantia: 'tal.garantia.registrar',
} as const;
