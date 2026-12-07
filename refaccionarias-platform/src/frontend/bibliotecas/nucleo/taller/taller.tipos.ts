/** Contrato de TAL (SPEC-TAL-001 §6.1, puntos 4 a 6). Los nombres salen de la especificación; lo que ella no fija se marca. */

export type NivelCombustible = 'vacio' | '1/4' | '1/2' | '3/4' | 'lleno';
export type ClasePertenencia = 'pertenencia' | 'dano';
export type MomentoLista = 'ingreso' | 'calidad';
export type TipoRespuesta = 'si_no' | 'bien_regular_mal' | 'texto';
export type CampoDeRecepcion =
  | 'lectura_uso'
  | 'nivel_combustible'
  | 'condiciones'
  | 'sintomas'
  | 'fecha_prometida'
  | 'pertenencias';

export interface RespuestaDeVerificacion {
  readonly puntoId: string;
  readonly respuesta: string;
  readonly nota?: string;
}
export interface PertenenciaDeRecepcion {
  readonly clase: ClasePertenencia;
  readonly descripcion: string;
}

/** `recepcion` del cuerpo de «Abrir» y de «Editar recepción». */
export interface DatosDeRecepcion {
  readonly lecturaUso?: number;
  readonly lecturaMenorNota?: string;
  readonly nivelCombustible?: NivelCombustible;
  readonly condiciones?: string;
  readonly observaciones?: string;
  readonly listaId?: string;
  readonly respuestas: readonly RespuestaDeVerificacion[];
  readonly pertenencias: readonly PertenenciaDeRecepcion[];
}

export interface AbrirOrden {
  readonly ordenId: string;
  readonly clienteId: string;
  readonly unidadId: string;
  readonly citaId?: string;
  readonly borradorId?: string;
  readonly motivoIngreso: string;
  readonly sintomas?: string;
  readonly fechaPrometida?: string;
  readonly recepcion: DatosDeRecepcion;
  readonly confirmarOrdenAbierta?: boolean;
}

export interface OrdenAbierta {
  readonly id: string;
  readonly folio: string;
  readonly estado: string;
  readonly version: number;
}

export interface OrdenConAbierta {
  readonly id: string;
  readonly folio: string;
  readonly estado: string;
}

export interface OrdenResumen {
  readonly id: string;
  readonly folio: string;
  readonly estado: string;
  readonly cliente: { readonly id: string; readonly nombre: string };
  readonly unidad: { readonly identificador: string; readonly descripcion: string | null };
  readonly motivoIngreso: string;
  readonly sinAceptacion: boolean;
  readonly creadoEn: string;
}

export interface ConsultaDeOrdenes {
  readonly pagina: number;
  readonly tamano: number;
  readonly q?: string;
  readonly estado?: string;
  readonly abiertas?: boolean;
}

export interface RespuestaGuardada {
  readonly puntoId: string;
  readonly numero: number;
  readonly texto: string;
  readonly tipoRespuesta: TipoRespuesta;
  readonly obligatorio: boolean;
  readonly respuesta: string | null;
  readonly nota: string | null;
}
export interface PertenenciaGuardada {
  readonly numero: number;
  readonly clase: ClasePertenencia;
  readonly descripcion: string;
  readonly retirada: boolean;
}

/** `GET …/recepcion`: `huella` es la que se manda al firmar. */
export interface RecepcionGuardada {
  readonly lecturaUso: number | null;
  readonly medidaUso: string | null;
  readonly lecturaMenorNota: string | null;
  readonly nivelCombustible: NivelCombustible | null;
  readonly condiciones: string | null;
  readonly observaciones: string | null;
  readonly listaId: string | null;
  readonly respuestas: readonly RespuestaGuardada[];
  readonly pertenencias: readonly PertenenciaGuardada[];
  readonly recibidaEn?: string;
  readonly aceptacionArchivoId?: string | null;
  readonly aceptacionNombre: string | null;
  readonly aceptacionMomento: string | null;
  readonly sinAceptacionMotivo: string | null;
  readonly huella: string;
  readonly version: number;
}

/** Códigos de `acciones`: lo que esta persona puede hacer ahora (la pantalla no repite la máquina de estados). */
export interface OrdenDetalle {
  readonly id: string;
  readonly folio: string;
  readonly estado: string;
  readonly estadoDesde: string;
  readonly cliente: { readonly id: string; readonly nombre: string };
  readonly unidad: {
    readonly id: string;
    readonly identificador: string;
    readonly descripcion: string | null;
    readonly placa: string | null;
    readonly numeroSerie: string | null;
    readonly tipoUnidadId?: string;
    readonly vehiculo?: string | null;
  };
  readonly asesor?: { readonly id: string; readonly nombre: string } | null;
  readonly complementarioPendiente?: boolean;
  readonly motivoIngreso: string;
  readonly sintomas: string | null;
  readonly fechaPrometida: string | null;
  readonly sinAceptacion: boolean;
  readonly alertas: readonly string[];
  readonly acciones: readonly string[];
  readonly version: number;
  readonly creadoEn: string;
}

export interface EntradaDeBitacora {
  readonly numero: number;
  readonly momento: string;
  readonly accion: string;
  readonly estadoAnterior: string | null;
  readonly estadoNuevo: string | null;
  readonly usuario: string | null;
  readonly nota: string | null;
}

export type Aceptacion =
  | {
      readonly nombre: string;
      readonly archivoId: string;
      readonly huella: string;
      readonly version: number;
    }
  | { readonly sinAceptacionMotivo: string; readonly version: number };

export interface BorradorDeRecepcion {
  readonly id: string;
  readonly titulo: string;
  readonly contenido: Readonly<Record<string, unknown>>;
  readonly actualizadoEn: string;
}

export interface PuntoDeLista {
  readonly id?: string;
  /** Lo trae el servidor; un punto quitado de la lista sigue en ella como inactivo (`activo: false`). */
  readonly numero?: number;
  readonly activo?: boolean;
  readonly texto: string;
  readonly tipoRespuesta: TipoRespuesta;
  readonly obligatorio: boolean;
}
export interface ListaDeVerificacion {
  readonly id: string;
  readonly nombre: string;
  readonly momento: MomentoLista;
  readonly tipoUnidadId: string | null;
  readonly activa: boolean;
  readonly puntos: readonly PuntoDeLista[];
  readonly version: number;
}
export interface DatosDeLista {
  readonly nombre: string;
  readonly momento: MomentoLista;
  readonly tipoUnidadId?: string | null;
  readonly activa: boolean;
  readonly puntos: readonly PuntoDeLista[];
  readonly version?: number;
}

/** `GET/PUT /tal/campos-recepcion/{tipoUnidadId}`: el servidor devuelve siempre los seis campos (IT-410). */
export interface CamposDeRecepcion {
  readonly tipoUnidadId: string;
  readonly campos: readonly { readonly campo: CampoDeRecepcion; readonly obligatorio: boolean }[];
}

export const ENTIDAD_FOTOS_INGRESO = 'tal_orden_ingreso';
export const ENTIDAD_FIRMA_INGRESO = 'tal_orden_firma_ingreso';
