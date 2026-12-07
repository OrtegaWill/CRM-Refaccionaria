import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';

/**
 * Permisos de FIN y POS que habilitan cada pantalla y cada acción de crédito (SPEC-FIN-001 §5.1; DEC-133). Viven aparte de
 * las pantallas: las rutas y el menú los usan sin cargarlas. Ocultar es comodidad; el servidor sigue siendo la autoridad.
 * `fin.abono.autorizar_reversa`, `fin.credito.autorizar_excedente` y `fin.saldo_inicial.autorizar_reversa` los usa el
 * servidor para el 428, no estas pantallas. Los saldos iniciales (§14.5) tienen permiso propio: ningún otro de FIN los
 * habilita.
 */
export const PERMISOS_FIN = {
  credito: 'fin.credito.administrar',
  abono: 'fin.abono.registrar',
  cobrar: 'pos.cobro.registrar',
  saldoInicial: 'fin.saldo_inicial.cargar',
  /** Por pagar (SPEC-FIN-002 §5.2): administrar consulta, programa y paga; consultar solo lee y hoy solo lo tiene el administrador (DN-25). */
  cxpAdministrar: 'fin.cxp.administrar',
  cxpConsultar: 'fin.cxp.consultar',
  consultarTerceros: 'ter.tercero.consultar',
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
