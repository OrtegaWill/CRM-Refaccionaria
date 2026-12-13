/** Contrato de control de calidad (SPEC-TAL-004 §6.1 punto 4; IT-536). Los nombres son los del servidor. */

export type ResultadoDeCalidad = 'pasa' | 'noPasa';
export type ResultadoDePrueba = 'correcta' | 'incorrecta' | 'noAplica';

export interface PruebaDeCalidad {
  readonly descripcion: string;
  readonly resultado: ResultadoDePrueba;
  readonly medicion?: string;
  readonly nota?: string;
}

export interface Retrabajo {
  readonly actividadId: string;
  readonly lineaId?: string;
  readonly descripcion: string;
  readonly tecnicoId: string;
}

export interface ControlDeCalidad {
  readonly controlId: string;
  readonly resultado: ResultadoDeCalidad;
  readonly listaId?: string;
  readonly respuestas: readonly {
    readonly puntoId: string;
    readonly respuesta?: string;
    readonly nota?: string;
  }[];
  readonly pruebas: readonly PruebaDeCalidad[];
  readonly motivo?: string;
  readonly observaciones?: string;
  readonly retrabajos: readonly Retrabajo[];
  readonly version: number;
}

export interface ControlRegistrado {
  readonly controlId: string;
  readonly ronda: number;
  readonly resultado: ResultadoDeCalidad;
  readonly estadoOrden: string;
  readonly acciones: readonly string[];
  readonly version: number;
}

export interface RondaDeCalidad {
  readonly controlId: string;
  readonly ronda: number;
  readonly resultado: ResultadoDeCalidad;
  readonly listaId: string | null;
  readonly motivo: string | null;
  readonly observaciones: string | null;
  readonly reviso: { readonly id: string; readonly nombre: string };
  readonly revisionIndependiente: boolean;
  readonly momento: string;
  readonly respuestas: readonly {
    readonly puntoId: string;
    readonly texto: string;
    readonly respuesta: string | null;
    readonly nota: string | null;
  }[];
  readonly pruebas: readonly (PruebaDeCalidad & { readonly numero: number })[];
  readonly retrabajos: readonly {
    readonly actividadId: string;
    readonly descripcion: string;
    readonly tecnico: { readonly id: string; readonly nombre: string };
    readonly estado: string;
  }[];
}

export const ENTIDAD_FOTOS_TERMINADO = 'tal_orden_terminado';
