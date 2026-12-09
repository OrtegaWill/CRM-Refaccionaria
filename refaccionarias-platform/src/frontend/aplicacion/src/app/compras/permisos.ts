import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';

/**
 * Permisos de COM que habilitan cada pantalla y cada acción (SPEC-COM-001 §5.1; DEC-133). Viven aparte de las pantallas:
 * las rutas y el menú los usan sin cargarlas. Ocultar es comodidad; el servidor sigue siendo la autoridad. **El costo**
 * (`cat.costo.consultar`) decide si se pide, se muestra y se envía: el almacenista recibe sin verlo; el comprador captura y ve.
 * `com.recepcion.autorizar` es propuesto (duda T8) y lo usa el servidor para el 428, no esta pantalla.
 */
export const PERMISOS_COM = {
  compra: 'com.compra.registrar',
  recibir: 'com.recepcion.registrar',
  devolver: 'com.devolucion.registrar',
  /** Requisiciones (IT-402; SPEC-COM-002 §9): las pide quien necesita mercancía, sin costos. */
  requisicion: 'com.requisicion.registrar',
  /** Documento del proveedor (IT-470; SPEC-COM-002 §9). Las lecturas valen también con `fin.cxp.administrar`. */
  documentoProveedor: 'com.documento_proveedor.registrar',
  cuentasPorPagar: 'fin.cxp.administrar',
  costo: 'cat.costo.consultar',
  consultarConceptos: 'cat.producto.consultar',
  consultarTerceros: 'ter.tercero.consultar',
  /** Leer los almacenes (para elegir el destino) pide el permiso de existencias de INV. */
  consultarAlmacenes: 'inv.existencia.consultar',
} as const;

type Permisos = readonly PermisoConcedido[];
const tiene = (p: Permisos, permiso: string) => p.some((x) => x.permiso === permiso);

export const con = (permiso: string) => (p: Permisos) => tiene(p, permiso);
export const cualquiera =
  (...permisos: string[]) =>
  (p: Permisos) =>
    permisos.some((x) => tiene(p, x));
export const todos =
  (...permisos: string[]) =>
  (p: Permisos) =>
    permisos.every((x) => tiene(p, x));
