/**
 * Contrato de CRM (SPEC-CRM-001 §6.1, punto 5). Los nombres son los de la especificación; nada se supone.
 * Un dato opcional sin valor viaja en `null`.
 */
export interface Persona {
  readonly id: string;
  readonly nombre: string;
}

export interface Relacionado {
  readonly tipo: string;
  readonly id: string;
  readonly folio: string;
}

export interface DatosRelacionado {
  readonly tipo: string;
  readonly id: string;
}

export type TipoDeInteraccion = 'nota' | 'llamada' | 'visita' | 'mensaje' | 'queja';
export type EstadoDeTarea = 'abierta' | 'cerrada';
export type VencimientoDeTarea = 'vencida' | 'hoy' | 'porVencer' | 'aTiempo';
export type OrigenDeTarea = 'manual' | 'automatica';

export interface Interaccion {
  readonly id: string;
  readonly tercero: Persona;
  readonly contacto: Persona | null;
  readonly tipo: TipoDeInteraccion;
  readonly momento: string;
  readonly resumen: string;
  readonly autor: Persona;
  readonly relacionado: Relacionado | null;
  readonly creadaEn: string;
}

export interface Tarea {
  readonly id: string;
  readonly tercero: Persona;
  readonly asunto: string;
  readonly responsable: Persona;
  /** `AAAA-MM-DD`. */
  readonly fechaCompromiso: string;
  readonly estado: EstadoDeTarea;
  /** `null` si está cerrada. Lo calcula el servidor con la fecha de la sucursal. */
  readonly vencimiento: VencimientoDeTarea | null;
  readonly resultado: string | null;
  readonly cerradaEn: string | null;
  readonly cerradaPor: Persona | null;
  readonly origen: OrigenDeTarea;
  readonly relacionado: Relacionado | null;
  readonly creadaPor: Persona | null;
  readonly creadaEn: string;
  readonly version: number;
}

export interface DatosDeTareaEnInteraccion {
  readonly asunto: string;
  readonly responsableId?: string;
  readonly fechaCompromiso: string;
}

/** Cuerpo de `POST /interacciones`. */
export interface DatosDeInteraccion {
  readonly terceroId: string;
  readonly contactoId?: string;
  readonly tipo: TipoDeInteraccion;
  readonly momento?: string;
  readonly resumen: string;
  readonly relacionado?: DatosRelacionado;
  readonly tarea?: DatosDeTareaEnInteraccion;
}

export interface RespuestaDeInteraccion {
  readonly interaccion: Interaccion;
  readonly tarea: Tarea | null;
}

/** Cuerpo de `POST /tareas`. */
export interface DatosDeTarea {
  readonly terceroId: string;
  readonly asunto: string;
  readonly responsableId?: string;
  readonly fechaCompromiso: string;
  readonly relacionado?: DatosRelacionado;
}

/** Cuerpo de `PUT /tareas/{id}`: lo ausente no cambia. */
export interface CambioDeTarea {
  readonly asunto?: string;
  readonly fechaCompromiso?: string;
  readonly version: number;
}

export interface Reasignacion {
  readonly responsableId: string;
  readonly version: number;
}

export interface Cierre {
  readonly resultado: string;
  readonly version: number;
}

export interface Paginacion {
  readonly pagina: number;
  readonly tamano: number;
}

export interface ConsultaDeInteracciones extends Paginacion {
  readonly terceroId: string;
  readonly tipo?: TipoDeInteraccion;
  readonly relacionadoId?: string;
  readonly desde?: string;
  readonly hasta?: string;
}

export interface ConsultaDeTareas extends Paginacion {
  readonly alcance?: 'mias' | 'equipo';
  readonly responsableId?: string;
  readonly sinResponsable?: boolean;
  readonly estado?: EstadoDeTarea;
  readonly vencimiento?: 'vencida' | 'hoy' | 'porVencer';
  readonly terceroId?: string;
}

export interface ConsultaDeResponsables extends Paginacion {
  readonly q?: string;
}

export interface DocumentoPendiente {
  readonly tipo: string;
  readonly titulo: string;
  readonly porVencer: number;
}

export interface Pendientes {
  readonly fecha: string;
  readonly vencidas: number;
  readonly paraHoy: number;
  readonly porVencer: number;
  readonly primeras: readonly Tarea[];
  readonly documentos: readonly DocumentoPendiente[];
  /** Solo viaja con `crm.actividad.consultar_todas`. */
  readonly equipo?: { readonly vencidas: number; readonly sinResponsable: number };
}

export interface FuenteDeSeguimiento {
  readonly tipo: string;
  readonly titulo: string;
}

export interface UltimaInteraccion {
  readonly id: string;
  readonly tipo: TipoDeInteraccion;
  readonly momento: string;
  readonly autor: Persona;
}

export interface TareaAbiertaDeFila {
  readonly id: string;
  readonly asunto: string;
  readonly fechaCompromiso: string;
  readonly vencimiento: VencimientoDeTarea | null;
}

export interface FilaDeSeguimiento {
  readonly tipo: string;
  readonly id: string;
  readonly folio: string;
  readonly tercero: Persona;
  readonly responsable: Persona | null;
  readonly importe: number;
  readonly moneda: string;
  readonly vigenteHasta: string;
  readonly estado: string;
  readonly porVencer: boolean;
  readonly ultimaInteraccion: UltimaInteraccion | null;
  readonly tareaAbierta: TareaAbiertaDeFila | null;
}

export type VistaDeSeguimiento = 'abiertos' | 'porVencer' | 'vencidos';

export interface Seguimiento {
  readonly fuentes: readonly FuenteDeSeguimiento[];
  readonly tipo: string | null;
  readonly vista: VistaDeSeguimiento;
  readonly datos: readonly FilaDeSeguimiento[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

export interface ConsultaDeSeguimiento extends Paginacion {
  readonly tipo?: string;
  readonly vista?: VistaDeSeguimiento;
  readonly responsableId?: string;
  readonly terceroId?: string;
}

export interface TareasDeResponsable {
  readonly responsable: Persona;
  readonly abiertas: number;
  readonly vencidas: number;
}

export interface IndicadorDeDocumento {
  readonly tipo: string;
  readonly titulo: string;
  readonly convertidas: number;
  readonly vencidas: number;
  readonly perdidas: number;
  readonly cerradas: number;
  /** Ya redondeado por el servidor; `null` si no hubo cierres. */
  readonly conversion: number | null;
}

export interface Indicadores {
  readonly periodo: { readonly desde: string; readonly hasta: string; readonly zona: string };
  readonly tareas: {
    readonly abiertas: number;
    readonly vencidas: number;
    readonly porResponsable: readonly TareasDeResponsable[];
  };
  readonly documentos: readonly IndicadorDeDocumento[];
}
