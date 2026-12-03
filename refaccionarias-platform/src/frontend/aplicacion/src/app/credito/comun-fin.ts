import type { EstadoDeDocumento, TipoDeMovimiento } from '@nucleo/finanzas';
import { formatearImporte } from '@nucleo/comun/importe';

/** Utilidades de las pantallas de crédito (IT-038). Los importes se muestran como los dice el servidor: no se recalculan. */

/** La moneda de la empresa cuando el servidor no manda la del documento (la sesión no la trae todavía). */
export const MONEDA_DE_LA_EMPRESA = 'MXN';

export const importeFin = (n: number | null | undefined, moneda = MONEDA_DE_LA_EMPRESA): string =>
  n === null || n === undefined ? '' : formatearImporte(n, moneda);

export const ETIQUETA_DE_DOCUMENTO: Readonly<Record<EstadoDeDocumento, string>> = {
  abierto: 'Abierto',
  saldado: 'Saldado',
  cancelado: 'Cancelado',
};

export const ETIQUETA_DE_MOVIMIENTO: Readonly<Record<TipoDeMovimiento, string>> = {
  cargo: 'Venta a crédito',
  abono: 'Abono',
  devolucion: 'Devolución',
  cancelacion: 'Cancelación',
  reversa: 'Reversa de abono',
  saldoFavor: 'Saldo a favor',
};

/** Los días vencidos en palabras: no se inventa nada si el servidor no manda el dato. */
export const diasVencidos = (n: number | null | undefined): string =>
  !n || n <= 0 ? '' : n === 1 ? '1 día' : `${n} días`;

export const MENSAJE_SIN_CREDITO =
  'Este cliente no tiene crédito asignado. Sin un límite asignado por una persona no hay crédito: no se inventa ninguno.';

export const TIPO_DE_MOTIVO_REVERSA = 'reversaAbono';
export const MENSAJE_SIN_MOTIVOS =
  'Todavía no hay motivos de reversa configurados. Pide al administrador que los dé de alta en Administración, Catálogos, Motivos.';
