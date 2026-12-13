/** Contrato de `GET /tal/tablero` y `GET /tal/unidades/{id}/expediente` (SPEC-TAL-001 §6.1 punto 4; IT-575). */
import type { GarantiaConsultada } from './garantias.tipos';

export interface Referencia {
  readonly id: string;
  readonly nombre: string;
}

export interface BahiaDeTarjeta {
  readonly id: string;
  readonly codigo: string;
  readonly nombre: string;
}

export interface TarjetaDeTablero {
  readonly ordenId: string;
  readonly folio: string;
  readonly unidad: {
    readonly id: string;
    readonly identificador: string;
    readonly descripcion: string;
    readonly placa?: string | null;
  };
  readonly vehiculo?: string | null;
  readonly cliente: Referencia;
  readonly tecnico?: Referencia | null;
  readonly bahia?: BahiaDeTarjeta | null;
  readonly fechaPrometida?: string | null;
  readonly diasEnEstado: number;
  readonly alertas: readonly string[];
}

export interface ColumnaDeTablero {
  readonly estado: string;
  readonly total: number;
  readonly tarjetas: readonly TarjetaDeTablero[];
}

export interface Tablero {
  readonly generadoEn: string;
  readonly truncado: boolean;
  readonly columnas: readonly ColumnaDeTablero[];
}

export interface FiltroDeTablero {
  readonly tecnicoId?: string;
  readonly bahiaId?: string;
  readonly soloRetrasadas?: boolean;
}

export interface LineaDeExpediente {
  readonly codigo: string;
  readonly descripcion: string;
  readonly cantidad: number;
}

/** De una `cancelada` solo llegan id, folio, fecha, estado y motivo. */
export interface OrdenDeExpediente {
  readonly id: string;
  readonly folio: string;
  readonly fecha: string;
  readonly estado: string;
  readonly cliente?: Referencia;
  readonly motivoIngreso?: string;
  readonly lecturaUso?: number;
  readonly trabajos?: readonly (LineaDeExpediente & { readonly estado: string })[];
  readonly refacciones?: readonly LineaDeExpediente[];
  /** Solo con `tal.importe.consultar`. */
  readonly totalAutorizado?: number;
  readonly motivo?: string;
}

export interface Expediente {
  readonly unidad: {
    readonly id: string;
    readonly identificador: string;
    readonly descripcion: string;
    readonly medidaUso: string;
    readonly lecturaUso?: number | null;
    readonly estado: string;
  };
  readonly propietarioActual: Referencia;
  readonly ordenes: {
    readonly total: number;
    readonly pagina: number;
    readonly tamano: number;
    readonly datos: readonly OrdenDeExpediente[];
  };
  readonly recomendaciones: readonly {
    readonly hallazgoId: string;
    readonly ordenId: string;
    readonly folio: string;
    readonly descripcion: string;
    readonly gravedad?: string | null;
    readonly fecha: string;
  }[];
  readonly garantias: readonly GarantiaConsultada[];
}
