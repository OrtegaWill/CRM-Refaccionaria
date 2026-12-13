/** Condiciones de cierre y cierre técnico (SPEC-TAL-004 §6.1 puntos 5 y 6). Los importes solo llegan con `tal.importe.consultar`. */
import type { Clasificacion } from './surtido.tipos';

export interface CondicionDeCierre {
  readonly condicion: string;
  readonly cumple: boolean;
  readonly lineas?: readonly string[];
  readonly actividades?: readonly string[];
  readonly ronda?: number;
  readonly codigo?: string;
}

export interface LineaDeCierre {
  readonly lineaId: string;
  readonly tipo: 'refaccion' | 'manoObra' | 'concepto';
  readonly estado: string;
  readonly autorizada: number;
  readonly consumida: number;
  readonly aCobrar: number;
  readonly noCobrada: number;
  readonly importe?: number;
}

export interface TotalesDeCierre {
  readonly subtotal: number;
  readonly impuestos: number;
  readonly total: number;
}

export interface AnticipoDeCierre {
  readonly anticipoId: string;
  readonly folio: string;
  readonly saldo: number;
  readonly aAplicar: number;
}

export interface CondicionesDeCierre {
  readonly cumple: boolean;
  readonly condiciones: readonly CondicionDeCierre[];
  readonly lineas: readonly LineaDeCierre[];
  readonly documento?: TotalesDeCierre;
  readonly anticipos?: readonly AnticipoDeCierre[];
  readonly porPagar?: number;
  readonly version: number;
}

export interface ConsumoNoCobrado {
  readonly lineaId: string;
  readonly cantidad: number;
  readonly clasificacion: Clasificacion;
  readonly motivo: string;
}

export interface CerrarOrden {
  readonly cierreId: string;
  readonly consumosNoCobrados: readonly ConsumoNoCobrado[];
  readonly totalEsperado: number;
  readonly version: number;
}

/** `POST …/cobro-complementario` (SPEC-TAL-004 §6.1 punto 6; DEC-266): cobra después lo consumido que no se cobró. */
export interface CobroComplementario {
  readonly cierreId: string;
  readonly lineas: readonly { readonly lineaId: string; readonly cantidad: number }[];
  readonly totalEsperado: number;
  readonly version: number;
}

export interface ComplementarioGenerado {
  readonly cierreId: string;
  readonly estado: string;
  readonly documento: {
    readonly id: string;
    readonly folio: string;
    readonly total?: number;
    readonly saldoPorPagar?: number;
  };
  readonly lineas: readonly { readonly lineaId: string; readonly cantidad: number }[];
  readonly advertencias: readonly string[];
  readonly version: number;
}

export interface OrdenCerrada {
  readonly cierreId: string;
  readonly estado: string;
  readonly documento: {
    readonly id: string;
    readonly folio: string;
    readonly total?: number;
    readonly saldoPorPagar?: number;
  } | null;
  readonly anticiposAplicados: readonly {
    readonly anticipoId: string;
    readonly importe?: number;
  }[];
  readonly advertencias: readonly string[];
  readonly version: number;
}
