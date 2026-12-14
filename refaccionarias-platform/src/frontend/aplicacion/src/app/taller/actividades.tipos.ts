/** Contrato de técnicos, bahías, asignaciones y actividades (SPEC-TAL-003 §6.1 punto 4; OC-08 y OC-15). Sin precios. */

export interface Referencia {
  readonly id: string;
  readonly nombre: string;
}

export interface Tecnico {
  readonly id: string;
  readonly usuario: Referencia;
  readonly especialidades: string | null;
  readonly activo: boolean;
  readonly version: number;
}

export interface Bahia {
  readonly id: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly tiposUnidad: readonly string[] | null;
  readonly activa: boolean;
  readonly ocupadaPor: readonly { readonly ordenId: string; readonly folio: string }[];
  readonly version: number;
}

export type Papel = 'diagnostico' | 'responsable' | 'apoyo';

export interface Asignacion {
  readonly id: string;
  readonly ordenId: string;
  readonly folio: string;
  readonly papel: Papel;
  readonly tecnico: Referencia;
  readonly bahiaId: string | null;
  readonly desde: string;
  readonly hasta: string | null;
  readonly motivoCambio: string | null;
  readonly version: number;
}

export interface Asignar {
  readonly asignacionId: string;
  readonly papel: Papel;
  readonly tecnicoId: string;
  readonly bahiaId?: string;
  readonly fechaPrometida?: string;
  readonly motivoCambio?: string;
  readonly version: number;
}

export interface Asignada {
  readonly asignacion: Asignacion;
  readonly estadoOrden: string;
  readonly advertencias: readonly { readonly codigo: string; readonly mensaje: string }[];
  readonly version: number;
}

export type ClaseDeActividad = 'diagnostico' | 'trabajo' | 'retrabajo' | 'incidencia';
export type EstadoDeActividad = 'pendiente' | 'enCurso' | 'pausada' | 'terminada' | 'cancelada';

export interface Actividad {
  readonly id: string;
  readonly ordenId: string;
  readonly lineaId: string | null;
  readonly clase: ClaseDeActividad;
  readonly descripcion: string;
  readonly tecnico: Referencia;
  readonly estado: EstadoDeActividad;
  readonly tiempoEstimadoMin: number | null;
  readonly minutosReales: number;
}

/** Un tramo de tiempo de la actividad; `version` es la de la fila (se manda al corregirlo). */
export interface Tramo {
  readonly id: string;
  readonly inicio: string;
  readonly fin: string | null;
  readonly motivoPausa: string | null;
  readonly corregido: string | null;
  readonly version: number;
}

/** La actividad como la manda `GET /ordenes/{id}/actividades`, con sus tramos (SPEC-TAL-003 §6.1 punto 4). */
export interface ActividadConTramos extends Actividad {
  readonly tramos: readonly Tramo[];
  readonly version: number;
}

/** `POST /ordenes/{id}/lineas/{lineaId}/cancelar` (mano de obra autorizada). */
export interface LineaCancelada {
  readonly lineaId: string;
  readonly estado: string;
  readonly motivo: string;
  readonly estadoOrden: string;
  readonly version: number;
}

export interface CrearActividad {
  readonly actividadId: string;
  readonly clase: Exclude<ClaseDeActividad, 'incidencia'>;
  readonly lineaId?: string;
  readonly descripcion: string;
  readonly tecnicoId: string;
  readonly tiempoEstimadoMin?: number;
}

export interface MiActividad {
  readonly id: string;
  readonly ordenId: string;
  readonly folio: string;
  readonly unidad: { readonly identificador: string; readonly descripcion: string | null };
  readonly clase: ClaseDeActividad;
  readonly descripcion: string;
  readonly estado: EstadoDeActividad;
  readonly estadoOrden: string;
  readonly fechaPrometida: string | null;
  readonly tiempoEstimadoMin: number | null;
  readonly minutosReales: number;
  readonly tramoAbiertoDesde: string | null;
  readonly refaccionesPendientes: number;
  readonly version: number;
}

export interface ActividadRespuesta {
  readonly actividad: Actividad;
  readonly estadoOrden: string;
  readonly version: number;
}

/** `POST /tal/ordenes/{id}/terminar-trabajo` (SPEC-TAL-003 §6.1 punto 8, transición 12). */
export interface TrabajoTerminado {
  readonly lineas: readonly { readonly lineaId: string; readonly estado: string }[];
  readonly estadoOrden: string;
  readonly version: number;
}

/** Condiciones del 422 `tal.orden.trabajo_incompleto`, todas juntas en `detalle`. */
export interface FaltaParaTerminar {
  readonly condicion: string;
  readonly lineas?: readonly string[] | null;
  readonly actividades?: readonly string[] | null;
}
