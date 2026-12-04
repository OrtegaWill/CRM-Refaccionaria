/**
 * Contrato de cancelaciones, devoluciones y reembolsos tal como lo fijan SPEC-VEN-003 §5.1 y SPEC-POS-001 §5.1 (IT-042;
 * DEC-132, DEC-133, DEC-135). **La pantalla no calcula cuánto se devuelve**: usa `calcular` y manda lo que éste responde.
 * Los anticipos tienen su contrato en `anticipos.tipos.ts`. Importes con dos decimales; cantidades con cuatro; enumerados en camelCase.
 */

import type { ImpuestoDeLinea } from './ventas.tipos';

export type DestinoDeDevolucion = 'vendible' | 'noVendible' | 'noReingresa';
export type ResolucionDeDevolucion = 'reembolso' | 'saldoFavor';

export interface LineaParaDevolver {
  readonly lineaId: string;
  readonly cantidad: number;
  readonly destino?: DestinoDeDevolucion;
  readonly almacenId?: string;
}

export interface CalcularDevolucionPeticion {
  readonly documentoId: string;
  readonly lineas: readonly LineaParaDevolver[];
  readonly resolucion: ResolucionDeDevolucion;
}

export interface LineaDeCalculoDeDevolucion {
  readonly lineaId: string;
  readonly vendida: number;
  readonly devueltaAntes: number;
  readonly devolvible: number;
  readonly cantidad: number;
  readonly importe: number;
  readonly base: number;
  readonly impuestos: readonly ImpuestoDeLinea[];
  readonly destino?: DestinoDeDevolucion;
  readonly almacenDestino?: string;
}

export interface DesgloseDeDevolucion {
  readonly absorbidoPorSaldoPendiente: number;
  readonly absorbidoPorCredito: number;
  /** Lo que sale de caja si la resolución es reembolso (o se vuelve saldo a favor). */
  readonly aResolver: number;
  readonly aPagosDeCaja: number;
  readonly aSaldoFavorAplicado: number;
  readonly aAnticipos: number;
}

export interface AutorizacionPrevista {
  readonly accion: string;
  readonly valorSolicitado: number;
  readonly unidad: 'importe' | 'dias' | 'porcentaje' | 'cantidad';
  /** Lo que el usuario puede autorizar por sí mismo (0 si nada): el servidor lo manda, la pantalla no lo usa para decidir. */
  readonly limiteUsuario?: number;
}

export interface CalculoDeDevolucion {
  readonly documentoId: string;
  readonly folio: string;
  readonly fechaDocumento: string;
  readonly diasTranscurridos: number;
  readonly plazoDias?: number | null;
  readonly fueraDePlazo: boolean;
  readonly lineas: readonly LineaDeCalculoDeDevolucion[];
  readonly importeDevolucion: number;
  readonly desglose: DesgloseDeDevolucion;
  readonly requiereAutorizacion: readonly AutorizacionPrevista[];
  readonly advertencias?: readonly { readonly codigo: string; readonly mensaje: string }[];
  readonly version: number;
}

/** Cuerpo de `POST /ven/devoluciones` (sin dinero de caja). La autorización viaja como `autorizacionId` en la raíz (interceptor). */
export interface RegistrarDevolucionPeticion {
  readonly devolucionId: string;
  readonly documentoId: string;
  readonly lineas: readonly {
    readonly lineaId: string;
    readonly cantidad: number;
    readonly destino: DestinoDeDevolucion;
    readonly almacenId?: string;
  }[];
  readonly resolucion: ResolucionDeDevolucion;
  readonly motivoId: string;
  readonly observaciones?: string;
  readonly version: number;
}

export interface DevolucionRegistrada {
  readonly id: string;
  readonly folio: string;
  readonly documentoId: string;
  readonly documentoFolio?: string;
  readonly estado: 'registrada';
  readonly importeDevolucion: number;
  readonly desglose: DesgloseDeDevolucion;
  readonly resolucion: ResolucionDeDevolucion;
  readonly lineas: readonly {
    readonly lineaId: string;
    readonly cantidad: number;
    readonly importe: number;
    readonly destino: DestinoDeDevolucion;
    readonly almacenId?: string;
    readonly movimientoId?: string;
  }[];
  readonly saldoFavor?: { readonly id: string; readonly importe: number } | null;
  readonly reembolso?: number;
  /** Verdadero si todas las líneas quedaron devueltas por completo. */
  readonly devueltoTotal: boolean;
  readonly version: number;
  readonly creadoEn: string;
}

export interface CancelarVentaPeticion {
  readonly cancelacionId: string;
  readonly motivoId: string;
  readonly observaciones?: string;
  readonly version: number;
}

export interface VentaCancelada {
  readonly cancelacionId: string;
  readonly documentoId: string;
  readonly folio: string;
  readonly estado: 'cancelado';
  readonly importeCancelado: number;
  readonly reembolsado?: number;
  readonly saldoFavorGenerado?: number;
  /** Lo que volvió al saldo de los anticipos aplicados; no es dinero de caja. */
  readonly anticiposRegresados?: number;
  readonly version: number;
}

// ---- reembolso en caja (POS) ----

export interface PagoReembolsable {
  readonly pagoId: string;
  readonly formaPagoId: string;
  readonly descripcion: string;
  readonly importe: number;
  readonly cambio: number;
  readonly reembolsado: number;
  readonly reembolsable: number;
  readonly turnoId?: string;
  readonly referencia?: string | null;
}

export interface PagosReembolsables {
  readonly pagos: readonly PagoReembolsable[];
  readonly turnoActual: { readonly abierto: boolean; readonly deDiaAnterior: boolean };
}

/** Un renglón de reembolso: la misma forma del pago original que compensa. Un reembolso electrónico lleva `referencia`. */
export interface ReembolsoPeticion {
  readonly pagoId: string;
  readonly compensaAPagoId: string;
  readonly formaPagoId: string;
  readonly importe: number;
  readonly referencia?: string;
}

export interface ReembolsarPeticion {
  readonly tipo: 'cancelacion' | 'devolucion';
  readonly operacionId: string;
  readonly documentoId: string;
  readonly motivoId: string;
  readonly observaciones?: string;
  readonly lineas?: readonly {
    readonly lineaId: string;
    readonly cantidad: number;
    readonly destino: DestinoDeDevolucion;
    readonly almacenId?: string;
  }[];
  readonly version: number;
  readonly reembolsos: readonly ReembolsoPeticion[];
}

export interface ReembolsoRegistrado {
  readonly tipo: 'cancelacion' | 'devolucion';
  readonly operacionId: string;
  readonly documentoId: string;
  readonly folio: string;
  readonly importeAReembolsar: number;
  readonly reembolsos: readonly {
    readonly pagoId: string;
    readonly compensaAPagoId: string;
    readonly formaPagoId: string;
    readonly importe: number;
    readonly referencia?: string | null;
  }[];
  readonly turnoId?: string;
  readonly resultado: DevolucionRegistrada | VentaCancelada;
}

// ---- saldo a favor ----

export interface AplicarSaldoFavorPeticion {
  readonly aplicacionId: string;
  readonly importe: number;
  readonly version: number;
}

export interface SaldoFavorAplicado {
  readonly documentoId: string;
  readonly folio: string;
  readonly aplicado: number;
  readonly saldoPorPagar: number;
  readonly saldoFavorRestante: number;
  readonly pagado: boolean;
  readonly version: number;
}

export interface ConsultaDeDevoluciones {
  readonly pagina: number;
  readonly tamano: number;
  readonly documentoId?: string;
  readonly folio?: string;
  readonly clienteId?: string;
  readonly desde?: string;
  readonly hasta?: string;
}

export interface ElementoDeDevolucion extends DevolucionRegistrada {
  readonly registradoPor?: { readonly id: string; readonly nombre: string };
}
