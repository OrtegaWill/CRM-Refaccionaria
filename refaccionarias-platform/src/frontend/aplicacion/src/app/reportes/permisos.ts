import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';

/**
 * Permisos de REP (SPEC-REP-001 §6.1 punto 6). Ocultar es comodidad: el servidor decide qué reportes hay en `GET /rep` y qué
 * se puede pedir. Los de alcance propio no ven a otra persona: el servidor fija el vendedor o el cajero.
 */
export const PERMISOS_REP = {
  ventas: 'rep.ventas.consultar',
  ventasPropias: 'rep.ventas.consultar_propias',
  caja: 'rep.caja.consultar',
  cajaPropios: 'rep.caja.consultar_propios',
  inventario: 'rep.inventario.consultar',
  margen: 'rep.margen.consultar',
  compras: 'rep.compras.consultar',
  pagar: 'rep.pagar.consultar',
  taller: 'rep.taller.consultar',
  bitacora: 'core.bitacora.consultar',
  costo: 'cat.costo.consultar',
  /** Con estos dos se abre la pantalla de documentos de VEN: el mismo criterio abre el documento de una fila. */
  vender: 'ven.venta.crear',
} as const;

type Permisos = readonly PermisoConcedido[];
export const tiene = (p: Permisos, permiso: string) => p.some((x) => x.permiso === permiso);

/** Cualquier permiso de REP: lo que habilita la sección. */
export const algunoDeRep = (p: Permisos): boolean =>
  [
    PERMISOS_REP.ventas,
    PERMISOS_REP.ventasPropias,
    PERMISOS_REP.caja,
    PERMISOS_REP.cajaPropios,
    PERMISOS_REP.inventario,
    PERMISOS_REP.margen,
    PERMISOS_REP.compras,
    PERMISOS_REP.pagar,
    PERMISOS_REP.taller,
    PERMISOS_REP.bitacora,
  ].some((x) => tiene(p, x));

/** Los filtros de persona que quien solo ve lo propio no puede cambiar (criterio 3). */
export function filtrosDePersonaVedados(p: Permisos): ReadonlySet<string> {
  const vedados = new Set<string>();
  if (tiene(p, PERMISOS_REP.ventasPropias) && !tiene(p, PERMISOS_REP.ventas))
    vedados.add('vendedorId');
  if (tiene(p, PERMISOS_REP.cajaPropios) && !tiene(p, PERMISOS_REP.caja)) vedados.add('cajeroId');
  return vedados;
}

/** ¿Puede abrir el documento que origina una fila? Igual que la pantalla de documentos de VEN. */
export const puedeAbrirDocumento = (p: Permisos): boolean =>
  tiene(p, PERMISOS_REP.vender) || tiene(p, PERMISOS_REP.ventas);

/** Los reportes de cuentas por pagar y antigüedad (IT-473, SPEC-REP-002): los abre `rep.pagar.consultar`. */
export const REPORTES_DE_PAGAR: ReadonlySet<string> = new Set(['por-pagar', 'antiguedad']);

/** El tipo `cobrar` de antigüedad exige además `rep.caja.consultar`: sin él, la opción ni se ofrece (el servidor responde 403). */
export const puedeVerCobrar = (p: Permisos): boolean => tiene(p, PERMISOS_REP.caja);
