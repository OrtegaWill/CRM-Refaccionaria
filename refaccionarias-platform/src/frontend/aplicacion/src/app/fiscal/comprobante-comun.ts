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

/** Por qué una nota de crédito sigue en espera y qué hacer (`fis.nota_credito.en_espera`, enmienda de DEC-195). */
export const MOTIVOS_DE_ESPERA: Readonly<
  Record<string, { readonly texto: string; readonly queHacer: string }>
> = {
  facturaNoTimbrada: {
    texto: 'La factura que ampara la venta no está timbrada.',
    queHacer: 'Esperar el timbrado.',
  },
  cancelacionEnCurso: {
    texto: 'La factura tiene una cancelación en curso.',
    queHacer: 'Esperar su resultado.',
  },
  sustitucionEnCurso: {
    texto: 'La factura tiene una sustitución en curso.',
    queHacer: 'Esperar su resultado.',
  },
  configuracionIncompleta: {
    texto: 'Falta configurar cómo se emiten las notas de crédito.',
    queHacer: 'El contador fija el tipo de relación, el uso y la forma de pago.',
  },
  formaNoDefinida: {
    texto: 'La factura no pagada no tiene forma de pago definida.',
    queHacer: 'El contador fija el tipo de relación, el uso y la forma de pago.',
  },
  topeExcedido: {
    texto: 'Las notas vigentes más esta pasan del total facturado.',
    queHacer: 'Revisar las notas de crédito vigentes de la venta.',
  },
  importeCero: {
    texto: 'La devolución vale cero.',
    queHacer: 'Ninguna acción hasta que el contador decida.',
  },
  clavesIncompletas: {
    texto: 'A alguna línea le falta la clave, la unidad o el impuesto.',
    queHacer: 'Completar las claves.',
  },
  preparacion: {
    texto: 'La configuración fiscal no está lista.',
    queHacer: 'Completar lo que falta.',
  },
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
