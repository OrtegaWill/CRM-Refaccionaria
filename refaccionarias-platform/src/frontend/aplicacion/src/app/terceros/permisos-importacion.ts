/**
 * Permiso de la importación de clientes y proveedores (IT-203; SPEC-TER-001 §14.3): alcance de empresa. Aplicar o
 * simular exige además `ter.tercero.crear` y `ter.tercero.editar`; con condiciones, `ter.tercero.condiciones`. Ocultar
 * es comodidad; el servidor sigue siendo la autoridad.
 */
export const PERMISO_IMPORTAR_TERCEROS = 'ter.tercero.importar';
