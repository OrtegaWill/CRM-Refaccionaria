/**
 * Contratos de bitácora, parámetros, catálogos, series, módulos y respaldo de CORE tal como los fija
 * SPEC-CORE-002 §5.1 (IT-020). Los enumerados viajan en camelCase y las fechas en ISO 8601 con zona.
 */
import type { PersonaRef } from '../autorizacion/autorizacion.tipos';

// ---- Bitácora ----

export interface RegistroDeBitacora {
  readonly id: string;
  readonly creadoEn: string;
  readonly usuario: PersonaRef;
  readonly dispositivoId?: string | null;
  readonly entidad: string;
  readonly entidadId?: string | null;
  readonly accion: string;
  /** Objetos JSON solo con los campos que cambiaron, sin secretos. */
  readonly valoresAnteriores?: Readonly<Record<string, unknown>> | null;
  readonly valoresNuevos?: Readonly<Record<string, unknown>> | null;
  readonly autorizacionId?: string | null;
  readonly correlacion?: string | null;
}

export interface ConsultaDeBitacora {
  /** ISO 8601 con zona. El rango es obligatorio y de 31 días como máximo. */
  readonly desde: string;
  readonly hasta: string;
  readonly usuarioId?: string;
  readonly entidad?: string;
  readonly entidadId?: string;
  readonly accion?: string;
  readonly pagina: number;
  readonly tamano: number;
}

// ---- Parámetros ----

export type TipoDeParametro = 'entero' | 'decimal' | 'logico' | 'texto' | 'lista';
export type NivelDeParametro = 'organizacion' | 'empresa' | 'sucursal';

export interface ValorDeParametro {
  readonly nivel: NivelDeParametro;
  readonly nivelId: string;
  readonly valor: unknown;
  readonly version: number;
}

export interface Parametro {
  readonly codigo: string;
  readonly modulo: string;
  readonly descripcion: string;
  readonly tipo: TipoDeParametro;
  readonly opciones?: readonly string[] | null;
  readonly minimo?: number | null;
  readonly maximo?: number | null;
  readonly nivelesPermitidos: readonly NivelDeParametro[];
  readonly valorPorOmision: unknown;
  readonly valorEfectivo: unknown;
  /** Nivel del que sale el valor efectivo (el contrato no lista los valores: puede ser también el de omisión). */
  readonly nivelEfectivo: string;
  readonly valores: readonly ValorDeParametro[];
  /** Clave opaca de lo que el parámetro elige (IT-062); nula o ausente si es un valor común. */
  readonly referencia?: string | null;
}

/** Cuerpo de `PUT /core/parametros/{codigo}`: `valor: null` quita la excepción del nivel. */
export interface CuerpoDeParametro {
  readonly nivel: NivelDeParametro;
  readonly valor: unknown;
  readonly version?: number;
}

// ---- Catálogos generales ----

export type NombreDeCatalogo = 'monedas' | 'formas-pago' | 'motivos' | 'divisiones-territoriales';

export interface ElementoDeCatalogo {
  readonly id: string;
  readonly clave: string;
  readonly descripcion: string;
  readonly activo: boolean;
  readonly version: number;
  /** `motivos`. */
  readonly tipo?: string | null;
  /** `divisiones-territoriales`. */
  readonly nivel?: string | null;
  readonly padreId?: string | null;
  /** `formas-pago` (IT-062): si pide referencia al cobrar. */
  readonly requiereReferencia?: boolean;
}

export interface DatosDeElementoDeCatalogo {
  readonly clave: string;
  readonly descripcion: string;
  readonly tipo?: string;
  readonly nivel?: string;
  readonly padreId?: string | null;
}

export interface CambioDeElementoDeCatalogo extends DatosDeElementoDeCatalogo {
  readonly activo: boolean;
  readonly version: number;
}

// ---- Series de folios ----

export interface SerieDeFolio {
  readonly id: string;
  readonly sucursalId: string;
  readonly tipoDocumento: string;
  readonly prefijo: string;
  readonly siguiente: number;
  readonly longitud: number;
  readonly activa: boolean;
  readonly version: number;
}

export interface DatosDeSerieNueva {
  readonly tipoDocumento: string;
  readonly prefijo: string;
  readonly siguiente: number;
  readonly longitud: number;
}

/** `siguiente` solo se manda si se adelanta; nunca hacia atrás. */
export interface CambioDeSerie {
  readonly prefijo?: string;
  readonly longitud?: number;
  readonly activa?: boolean;
  readonly siguiente?: number;
  readonly version: number;
}

// ---- Módulos ----

export interface ModuloDeCore {
  readonly codigo: string;
  readonly nombre: string;
  readonly requiere: readonly string[];
  readonly habilitado: boolean;
  readonly obligatorio: boolean;
}

// ---- Respaldo ----

export type ResultadoDeRespaldo = 'correcto' | 'fallido' | 'sin-respaldo';

/** Última falla de una tarea programada cuya ejecución más reciente falló (CP-CORE-56). */
export interface TareaFallida {
  readonly tarea: string;
  readonly falloEn: string;
  readonly detalle?: string | null;
}

/** Vencimiento del certificado con el que el servidor sirve HTTPS (DEC-212, N-04). El semáforo lo calcula el servidor. */
export interface CertificadoDelServidor {
  readonly venceEn: string;
  readonly diasRestantes: number;
  readonly semaforo: 'verde' | 'amarillo' | 'rojo';
}

export interface EstadoDeRespaldo {
  readonly ultimoRespaldoEn?: string | null;
  readonly resultado: ResultadoDeRespaldo;
  readonly semaforo: 'verde' | 'rojo';
  readonly discoUsoPorcentaje?: number | null;
  readonly tareasFallidas?: readonly TareaFallida[];
  /** Nulo cuando el servidor no usa certificado propio. */
  readonly certificado?: CertificadoDelServidor | null;
}

// ---- Archivos ----

export interface ArchivoGuardado {
  readonly id: string;
  readonly nombre: string;
  readonly tipo: string;
  readonly tamano: number;
  readonly creadoEn: string;
}
