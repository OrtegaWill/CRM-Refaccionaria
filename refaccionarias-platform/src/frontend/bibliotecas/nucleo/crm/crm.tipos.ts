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
  readonly estado?: EstadoDeTarea | 'todos';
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
  /** Filtro: además de las vistas de la fila, `todos` (PR 687). */
  readonly vista?: VistaDeSeguimiento | 'todos';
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
  /** Oportunidades abiertas de la sucursal por etapa, al momento (IT-435). */
  readonly oportunidadesPorEtapa: readonly OportunidadesDeEtapa[];
  /** `null` si no se pidió N (`diasSinCompra`): no hay valor por omisión. */
  readonly clientesSinCompra: ClientesSinCompra | null;
}

export interface OportunidadesDeEtapa {
  readonly etapa: EtapaResumen;
  readonly orden: number;
  readonly oportunidades: number;
}

export interface UltimaCompra {
  readonly folio: string;
  readonly fecha: string;
  readonly total: number;
  readonly moneda: string;
}

export interface ClienteSinCompra {
  readonly terceroId: string;
  readonly nombre: string;
  /** `null`: nunca compró. */
  readonly ultimaCompra: UltimaCompra | null;
}

export interface ClientesSinCompra {
  readonly dias: number;
  readonly total: number;
  readonly pagina: number;
  readonly tamano: number;
  readonly elementos: readonly ClienteSinCompra[];
}

/** N y la página de «clientes sin compra»; N lo escribe la persona. */
export interface ConsultaSinCompra extends Paginacion {
  readonly dias: number;
}

// ---- Embudo y etapas (SPEC-CRM-002 §5 y §6; IT-435) ----

/** Lo de una moneda dentro de una etapa. Las monedas nunca se suman. `ponderado` es una estimación. */
export interface TotalDeEmbudo {
  readonly moneda: string;
  readonly oportunidades: number;
  readonly montoEstimado: number;
  readonly ponderado: number;
}

export interface EtapaDeEmbudo {
  readonly etapa: EtapaResumen;
  readonly orden: number;
  readonly totales: readonly TotalDeEmbudo[];
}

export interface Embudo {
  readonly etapas: readonly EtapaDeEmbudo[];
  /** Texto del servidor que rotula el ponderado como estimación. */
  readonly rotuloDelPonderado: string;
}

export interface DatosDeEtapa {
  readonly nombre: string;
  readonly orden: number;
  readonly probabilidadBase: number;
  readonly tipo: TipoDeEtapa;
}

/** `version` y solo lo que cambió (nombre, orden, probabilidadBase, activa). */
export interface CambioDeEtapa {
  readonly version: number;
  readonly nombre?: string;
  readonly orden?: number;
  readonly probabilidadBase?: number;
  readonly activa?: boolean;
}

// ---- Prospectos y oportunidades (SPEC-CRM-002 §4 a §7; IT-417 e IT-425) ----

export type EstadoDeOportunidad = 'abierta' | 'ganada' | 'perdida';
export type TipoDeEtapa = 'abierta' | 'ganada' | 'perdida';

export interface EtapaResumen {
  readonly id: string;
  readonly nombre: string;
  readonly tipo: TipoDeEtapa;
}

export interface Etapa {
  readonly id: string;
  readonly nombre: string;
  readonly orden: number;
  readonly probabilidadBase: number;
  readonly tipo: TipoDeEtapa;
  readonly activa: boolean;
  readonly version: number;
}

export interface HistorialDeOportunidad {
  readonly versionResultante: number;
  readonly etapaAnterior: EtapaResumen | null;
  readonly etapaNueva: EtapaResumen | null;
  readonly momento: string;
  readonly usuario: Persona;
}

export interface Oportunidad {
  readonly id: string;
  readonly tercero: Persona;
  readonly titulo: string;
  readonly montoEstimado: number;
  /** Código de tres letras; no hay tipo de cambio. */
  readonly moneda: string;
  readonly etapa: EtapaResumen | null;
  /** 0 a 100. */
  readonly probabilidad: number;
  readonly fechaEsperada: string | null;
  readonly responsable: Persona;
  readonly estado: EstadoDeOportunidad;
  readonly motivoCierreId: string | null;
  readonly cerradaEn: string | null;
  readonly relacionado: Relacionado | null;
  readonly creadaPor: Persona | null;
  readonly creadaEn: string;
  readonly version: number;
  /** Solo viaja en la ficha (`GET /oportunidades/{id}`). */
  readonly historial?: readonly HistorialDeOportunidad[] | null;
}

export interface ConsultaDeOportunidades extends Paginacion {
  readonly estado?: EstadoDeOportunidad;
  readonly etapaId?: string;
  readonly terceroId?: string;
}

/** Cuerpo de `POST /oportunidades` (`PeticionDeOportunidad`). Opcionales sin valor no se mandan. */
export interface DatosDeOportunidad {
  readonly terceroId: string;
  readonly titulo: string;
  readonly montoEstimado: number;
  /** Tres letras mayúsculas. */
  readonly moneda: string;
  /** `AAAA-MM-DD`; no puede ser anterior a hoy. */
  readonly fechaEsperada?: string;
  /** 0 a 100. */
  readonly probabilidad?: number;
}

/** Cuerpo de `PUT /oportunidades/{id}`: lo ausente no cambia; `null` solo vacía la fecha esperada. */
export interface CambioDeOportunidad {
  readonly titulo?: string;
  readonly montoEstimado?: number;
  readonly moneda?: string;
  readonly fechaEsperada?: string | null;
  readonly probabilidad?: number;
  readonly version: number;
}

/** Cuerpo de `POST /oportunidades/{id}/avanzar`. */
export interface AvanceDeOportunidad {
  readonly etapaId: string;
  readonly probabilidad?: number;
  readonly version: number;
}

/** Cuerpo de `POST /oportunidades/{id}/ganar`. */
export interface GanarOportunidad {
  readonly relacionado?: DatosRelacionado;
  readonly version: number;
}

/** Cuerpo de `POST /oportunidades/{id}/perder`. El motivo es obligatorio (BR-CRM-003). */
export interface PerderOportunidad {
  readonly motivoId: string;
  readonly version: number;
}

/** Un motivo activo del catálogo `motivos` (`GET /core/catalogos/motivos`). Son del negocio: no se siembran. */
export interface MotivoDeCrm {
  readonly id: string;
  readonly clave: string;
  readonly descripcion: string;
  readonly tipo: string;
  readonly activo?: boolean;
}

export interface Prospecto {
  /** El prospecto es un tercero con el rol `prospecto`: su id es el del tercero. */
  readonly tercero: Persona;
  readonly origen: string | null;
  readonly interes: string | null;
  readonly calificacion: string | null;
  readonly roles: readonly string[];
  readonly convertidoEn: string | null;
  readonly convertidoPor: Persona | null;
  readonly registradoPor: Persona | null;
  readonly registradoEn: string;
  readonly version: number;
}

export interface ConsultaDeProspectos extends Paginacion {
  readonly convertido?: boolean;
}

// ---- Segmentos (SPEC-CRM-002 §5 y §6 punto 6; US-CRM-012; RutasDeCrm «/segmentos») ----

export type RolDeSegmento = 'cliente' | 'proveedor' | 'prospecto';

/** Esquema versión 1. Entre criterios, todos; dentro de uno, basta un valor. Un criterio ausente no filtra. */
export interface CriteriosDeSegmento {
  readonly version: 1;
  readonly clasificaciones?: readonly string[];
  readonly roles?: readonly RolDeSegmento[];
  readonly conUnidades?: boolean;
  /** Las dos fechas van juntas (AAAA-MM-DD) y `desde` no es posterior a `hasta`. */
  readonly compras?: { readonly desde: string; readonly hasta: string };
}

export interface Segmento {
  readonly id: string;
  readonly nombre: string;
  readonly criterios: CriteriosDeSegmento;
  readonly creadoEn: string;
  readonly version: number;
}

export interface DatosDeSegmento {
  readonly nombre: string;
  readonly criterios: CriteriosDeSegmento;
}

/** Solo lo que cambió, más `version`. `nombre` y `criterios`, si van, no se vacían. */
export interface CambioDeSegmento {
  readonly nombre?: string;
  readonly criterios?: CriteriosDeSegmento;
  readonly version: number;
}

export interface UltimaCompraDeSegmento {
  readonly folio: string;
  readonly fecha: string;
  readonly total: number;
  readonly moneda: string;
}

export interface TerceroDeSegmento {
  readonly terceroId: string;
  readonly nombre: string;
  readonly ultimaCompra: UltimaCompraDeSegmento | null;
}

export interface ConsultaDeTercerosDeSegmento extends Paginacion {
  /** Entero de 1 en adelante, sin coma. Ausente = no se filtra por días. */
  readonly diasSinCompra?: number;
}

/** Cuerpo de `POST /prospectos`: nombre y un medio de contacto (teléfono o correo); lo demás es opcional. */
export interface DatosDeProspecto {
  readonly nombre: string;
  readonly telefono?: string;
  readonly correo?: string;
  readonly origen?: string;
  readonly interes?: string;
  readonly calificacion?: string;
}

/** Cuerpo de `PUT /prospectos/{id}`: lo ausente no cambia, `null` lo vacía. */
export interface CambioDeProspecto {
  readonly origen?: string | null;
  readonly interes?: string | null;
  readonly calificacion?: string | null;
  readonly version: number;
}
