import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';

/**
 * Permisos de VEN y POS que habilitan cada pantalla y cada acción (SPEC-VEN-001 §6.1 y SPEC-POS-001 §5.1; DEC-131).
 * Viven aparte de las pantallas: las rutas y el menú los usan sin cargarlas. Ocultar es comodidad; el servidor sigue
 * siendo la autoridad. Sin el permiso, la acción no aparece.
 */
export const PERMISOS_VEN = {
  vender: 'ven.venta.crear',
  consultarVentas: 'rep.ventas.consultar',
  descuentoManual: 'ven.descuento.manual',
  precioManual: 'ven.precio.modificar',
  reglas: 'cat.precio.administrar',
  costo: 'cat.costo.consultar',
  cobrar: 'pos.cobro.registrar',
  anticipo: 'ven.anticipo.recibir',
  cancelar: 'ven.venta.cancelar',
  devolver: 'ven.devolucion.registrar',
  cotizar: 'ven.cotizacion.crear',
  cotizacionesTodas: 'ven.cotizacion.consultar_todas',
  verCredito: 'fin.credito.administrar',
  saldoFavor: 'fin.abono.registrar',
  abrirTurno: 'pos.turno.abrir',
  movimiento: 'pos.movimiento.registrar',
  autorizarRetiro: 'pos.movimiento.autorizar_retiro',
  corte: 'pos.corte.realizar',
  autorizarDiferencia: 'pos.corte.autorizar_diferencia',
  reabrir: 'pos.turno.reabrir',
  cajas: 'core.sucursal.administrar',
  consultarCaja: 'rep.caja.consultar',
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
