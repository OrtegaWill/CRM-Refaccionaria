/**
 * Permisos de TER y CAT que habilitan cada subsección y cada acción (SPEC-TER-001 y SPEC-CAT-001 §5.1;
 * DEC-115, punto 1). Viven aparte de las pantallas: las rutas y el menú los usan sin cargarlas. Ocultar es
 * comodidad; el servidor sigue siendo la autoridad.
 */
export const PERMISOS_TER = {
  consultar: 'ter.tercero.consultar',
  crear: 'ter.tercero.crear',
  editar: 'ter.tercero.editar',
  /** Permiso limitado (DEC-219 H-29 A, provisional): solo contactos y direcciones. `editar` también los escribe. */
  editarContacto: 'ter.tercero.editar_contacto',
  condiciones: 'ter.tercero.condiciones',
  inactivar: 'ter.tercero.inactivar',
  bloquear: 'ter.tercero.bloquear',
  unidades: 'ter.unidad.administrar',
  /** SPEC-TER-001 §14.3, alcance de empresa. Simular o aplicar pide además `crear` y `editar`. */
  importar: 'ter.tercero.importar',
} as const;

/**
 * IT-620 (SPEC-VEN-004 §5): «Consumos por unidad» cuelga de Clientes pero el permiso es de REP, como `GET /ven/consumos-por-unidad`
 * (IT-608 D2). Elegir el cliente pide además `PERMISOS_TER.consultar`.
 */
export const PERMISO_CONSUMOS = 'rep.ventas.consultar';

export const PERMISOS_CAT = {
  consultarConceptos: 'cat.producto.consultar',
  administrarConceptos: 'cat.producto.administrar',
  consultarPrecios: 'cat.precio.consultar',
  administrarPrecios: 'cat.precio.administrar',
  consultarCosto: 'cat.costo.consultar',
  /** SPEC-CAT-002 §5 (IT-600): alta y cancelación del precio de la sucursal de la sesión (alcance sucursal). */
  administrarPrecioSucursal: 'cat.precio_sucursal.administrar',
} as const;
