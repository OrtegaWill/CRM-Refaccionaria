import { InjectionToken } from '@angular/core';
import type {
  EstadoDeComprobante,
  EstadoFiscalDeDocumento,
  TipoDeComprobante,
} from '@nucleo/fiscal';
import type { TonoInsignia } from '@ui';

/** Cada cuánto se vuelve a leer: 5 s con el diálogo o el panel abierto y 60 s en las listas (SPEC-FIS-001 §6.1 punto 17). */
export const INTERVALOS_FISCALES = new InjectionToken<{
  dialogo: number;
  lista: number;
  /** Pausa antes de volver a pedir la vista previa mientras se escribe el uso. */
  vistaPrevia?: number;
}>('INTERVALOS_FISCALES', {
  providedIn: 'root',
  factory: () => ({ dialogo: 5_000, lista: 60_000 }),
});

/** Insignia de cada estado del punto 4: siempre con texto. */
export const ESTADOS_DE_COMPROBANTE: Readonly<
  Record<EstadoDeComprobante, { readonly texto: string; readonly tono: TonoInsignia }>
> = {
  pendiente: { texto: 'En cola', tono: 'informacion' },
  porConfirmar: { texto: 'Por confirmar', tono: 'advertencia' },
  timbrado: { texto: 'Timbrada', tono: 'correcto' },
  rechazado: { texto: 'Rechazada', tono: 'peligro' },
  descartado: { texto: 'Descartada', tono: 'neutra' },
  cancelacionEnProceso: { texto: 'Cancelación en proceso', tono: 'advertencia' },
  cancelado: { texto: 'Cancelada', tono: 'neutra' },
};

export const TIPOS_DE_COMPROBANTE: Readonly<Record<TipoDeComprobante, string>> = {
  ingreso: 'Factura',
  global: 'Factura global',
  egreso: 'Nota de crédito',
};

/** Todavía puede cambiar solo: vale la pena volver a leerlo. */
export const sigueEnMovimiento = (estado: EstadoDeComprobante): boolean =>
  estado === 'pendiente' || estado === 'porConfirmar' || estado === 'cancelacionEnProceso';

/** Lo que muestra la venta (punto 17): «Facturada», «En la global», «En cola» o «Sin comprobante». */
export function estadoEnLaVenta(e: EstadoFiscalDeDocumento): {
  readonly texto: string;
  readonly tono: TonoInsignia;
} {
  if (!e.amparado) return { texto: 'Sin comprobante', tono: 'neutra' };
  if (e.tipo === 'global') return { texto: 'En la global', tono: 'correcto' };
  return e.estado === 'pendiente' || e.estado === 'porConfirmar'
    ? { texto: 'En cola', tono: 'informacion' }
    : { texto: 'Facturada', tono: 'correcto' };
}

/**
 * Llama a `tarea` cada `ms` mientras `sigue()` sea verdadero, sin encimar llamadas. Devuelve cómo detenerlo; quien lo usa
 * lo detiene al destruirse.
 */
export function repetir(ms: number, sigue: () => boolean, tarea: () => Promise<void>): () => void {
  let detenido = false;
  let reloj: ReturnType<typeof setTimeout> | undefined;
  const programar = () => {
    reloj = setTimeout(async () => {
      if (detenido) return;
      if (sigue()) await tarea();
      if (!detenido) programar();
    }, ms);
  };
  programar();
  return () => {
    detenido = true;
    clearTimeout(reloj);
  };
}
