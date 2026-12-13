/** Crédito y entrega de la unidad (SPEC-TAL-004 §6.1 puntos 7, 8 y 10). Los importes solo llegan con `tal.importe.consultar`. */
export type CondicionDePago = 'sinCobro' | 'pagado' | 'credito' | 'conSaldo' | 'documentoCancelado';

export interface DocumentoParaEntrega {
  readonly id: string;
  readonly clase: 'principal' | 'complementario';
  readonly folio: string;
  readonly estado: string;
  readonly aCredito: boolean;
  readonly total?: number;
  readonly saldoPorPagar?: number;
}

/** Lo propuesto por los parámetros `tal.garantia_*`; nulo lo vacío. */
export interface GarantiaPropuesta {
  readonly dias: number | null;
  readonly uso: number | null;
}

/** `GET …/entrega`: no guarda nada. */
export interface EntregaPrevia {
  readonly estado: string;
  readonly condicionPago: CondicionDePago;
  readonly saldo?: number;
  readonly documentos: readonly DocumentoParaEntrega[];
  readonly lecturaIngreso: number | null;
  readonly manoObra: GarantiaPropuesta;
  readonly refaccion: GarantiaPropuesta;
  readonly lineasConGarantia: readonly string[];
  readonly version: number;
  /** Nula mientras la orden no se ha entregado (IT-573). */
  readonly entrega: EntregaGuardada | null;
}

/**
 * La entrega guardada. El saldo solo llega con `tal.importe.consultar` y el archivo de la firma solo con
 * `tal.orden.consultar_todas`.
 */
export interface EntregaGuardada {
  readonly entregaId: string;
  readonly momento: string;
  readonly entrego: { readonly id: string; readonly nombre: string };
  readonly recibioNombre: string;
  readonly lecturaUsoSalida: number | null;
  readonly condicionPago: CondicionDePago;
  readonly saldoAlEntregar?: number;
  readonly aceptacionArchivoId?: string;
  readonly sinAceptacionMotivo?: string;
  readonly garantias: readonly GarantiaOtorgada[];
}

export interface PasarACredito {
  readonly clase: 'principal' | 'complementario';
  readonly version: number;
}

export interface PasadoACredito {
  readonly documentoId: string;
  readonly importeACredito?: number;
  readonly vence: string;
  readonly saldoPorPagar: number;
  readonly version: number;
}

export interface GarantiaPedida {
  readonly lineaId: string;
  readonly dias?: number;
  readonly uso?: number;
  readonly condiciones?: string;
}

export interface Entregar {
  readonly entregaId: string;
  readonly lecturaUsoSalida?: number;
  readonly recibioNombre: string;
  readonly aceptacionArchivoId?: string;
  readonly sinAceptacionMotivo?: string;
  readonly garantias: readonly GarantiaPedida[];
  readonly version: number;
}

export interface GarantiaOtorgada {
  readonly id: string;
  readonly lineaId: string;
  readonly tipo: string;
  readonly desde: string;
  readonly vigenteHastaFecha?: string;
  readonly vigenteHastaUso?: number;
  readonly condiciones?: string;
}

export interface Entregada {
  readonly entregaId: string;
  readonly estado: string;
  readonly condicionPago: CondicionDePago;
  readonly saldoAlEntregar?: number;
  readonly garantias: readonly GarantiaOtorgada[];
  readonly version: number;
}
