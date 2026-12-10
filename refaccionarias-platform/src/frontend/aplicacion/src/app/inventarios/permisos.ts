import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';

/**
 * Permisos de INV que habilitan cada subsección y cada acción (SPEC-INV-001 y SPEC-INV-002 §5.1; DEC-122, punto 4).
 * Viven aparte de las pantallas: las rutas y el menú los usan sin cargarlas. Ocultar es comodidad; el servidor sigue
 * siendo la autoridad. Los costos y la valuación exigen además `cat.costo.consultar`.
 */
export const PERMISOS_INV = {
  consultar: 'inv.existencia.consultar',
  registrar: 'inv.movimiento.registrar',
  liberarReserva: 'inv.reserva.liberar',
  autorizarNegativo: 'inv.negativo.autorizar',
  contar: 'inv.conteo.ejecutar',
  solicitarAjuste: 'inv.ajuste.solicitar',
  autorizarAjuste: 'inv.ajuste.autorizar',
  solicitarTraspaso: 'inv.traspaso.solicitar',
  autorizarTraspaso: 'inv.traspaso.autorizar',
  recibirTraspaso: 'inv.traspaso.recibir',
  recalcularSaldos: 'inv.saldo.recalcular',
  administrarAlmacenes: 'core.sucursal.administrar',
  consultarRedCantidad: 'inv.existencia.consultar_red_cantidad',
  costo: 'cat.costo.consultar',
  consultarConceptos: 'cat.producto.consultar',
} as const;

type Permisos = readonly PermisoConcedido[];
const tiene = (p: Permisos, permiso: string) => p.some((x) => x.permiso === permiso);

/** Con ese permiso. */
export const con = (permiso: string) => (p: Permisos) => tiene(p, permiso);
/** Con cualquiera de esos permisos. */
export const cualquiera =
  (...permisos: string[]) =>
  (p: Permisos) =>
    permisos.some((x) => tiene(p, x));
/** Con todos esos permisos. */
export const todos =
  (...permisos: string[]) =>
  (p: Permisos) =>
    permisos.every((x) => tiene(p, x));
