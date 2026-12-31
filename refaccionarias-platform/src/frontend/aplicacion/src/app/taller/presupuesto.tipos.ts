/**
 * Contrato de OC-09 a OC-13 (SPEC-TAL-002 §6.1 punto 4), con los nombres de `ModelosDePresupuesto.cs` y
 * `ModelosDeAutorizacion.cs`. Los importes llegan solo con `tal.importe.consultar`: por eso son opcionales.
 */

export type Gravedad = 'baja' | 'media' | 'alta';
export type ClaseDeHallazgo = 'necesario' | 'recomendacion';
export type TipoDeLinea = 'refaccion' | 'manoObra' | 'concepto';
export type Medio = 'presencial' | 'telefono' | 'mensaje';
export type Resultado = 'total' | 'parcial' | 'rechazo';

export interface Hallazgo {
  readonly id: string;
  readonly ordenId: string;
  readonly numero: number;
  readonly descripcion: string;
  readonly gravedad: Gravedad | null;
  readonly clase: ClaseDeHallazgo;
  readonly origen: string;
  readonly estado: string;
  readonly motivoDescarte: string | null;
  readonly creadoEn: string;
  readonly version: number;
}
export interface DatosDeHallazgo {
  readonly hallazgoId: string;
  readonly descripcion: string;
  readonly gravedad: Gravedad;
  readonly clase: ClaseDeHallazgo;
  readonly version: number;
}
export interface HallazgoRespuesta {
  readonly hallazgo: Hallazgo;
  readonly ordenVersion: number;
}

export interface LineaDeOrden {
  readonly id: string;
  readonly numero: number;
  readonly tipo: TipoDeLinea;
  readonly libre: boolean;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly descripcion: string;
  readonly unidad: { readonly clave: string; readonly nombre: string };
  readonly cantidades: {
    readonly presupuestada: number;
    readonly autorizada: number;
    readonly reservada: number;
    readonly porSurtir: number;
  };
  readonly estado: string;
  /** Solo la dice el servidor (AUT y vehículo en la unidad); informa, no impide. */
  readonly compatibilidad?: 'aplica' | 'verificar' | 'sin_aplicacion' | null;
  readonly almacenId: string | null;
  readonly existencia?: { readonly disponible: number };
  readonly precioLista?: number;
  readonly precioConvenido?: number;
  readonly precioAplicado?: number;
  readonly descuento?: {
    readonly tipo: string;
    readonly porcentaje: number;
    readonly monto: number;
  };
  /** El porcentaje capturado a mano, aunque se haya aplicado otro descuento mayor. */
  readonly descuentoManual?: number;
  readonly importe?: number;
  readonly tecnicoId: string | null;
  readonly tiempoEstimadoMin: number | null;
  readonly hallazgoId: string | null;
}

export interface Presupuesto {
  readonly id: string;
  readonly version: number;
  readonly esComplementario: boolean;
  readonly estado: string;
  readonly vencido: boolean;
  readonly vigenteHasta: string | null;
  readonly moneda: string;
  readonly subtotal?: number;
  readonly descuentoTotal?: number;
  readonly impuestos?: number;
  readonly total?: number;
  readonly observaciones: string | null;
  readonly lineas: readonly LineaDeOrden[];
  readonly advertencias: readonly { readonly codigo: string; readonly mensaje: string }[];
  readonly huella: string | null;
  readonly enviadoEn: string | null;
  readonly ordenVersion: number;
}

export interface ResumenDePresupuesto {
  readonly id: string;
  readonly version: number;
  readonly esComplementario: boolean;
  readonly estado: string;
  readonly vencido: boolean;
  readonly total?: number;
}

export interface DatosDeLinea {
  readonly lineaId: string;
  readonly tipo: TipoDeLinea;
  readonly conceptoId?: string;
  readonly descripcion?: string;
  readonly cantidad: number;
  readonly almacenId?: string;
  readonly precioConvenido?: number;
  readonly descuentoManual?: number;
  readonly tecnicoId?: string;
  readonly tiempoEstimadoMin?: number;
  readonly hallazgoId?: string;
  readonly version: number;
}

export interface EnviarDatos {
  readonly totalEsperado: number;
  readonly observaciones?: string;
  readonly version: number;
}

export interface Autorizacion {
  readonly id: string;
  readonly presupuestoId: string;
  readonly presupuestoVersion: number;
  readonly resultado: Resultado;
  readonly autorizoNombre: string;
  readonly medio: Medio;
  readonly totalAutorizado?: number;
  readonly corrigeId: string | null;
  readonly autorizadaEn: string;
  readonly lineas: readonly {
    readonly lineaId: string;
    readonly decision: 'autorizada' | 'rechazada';
    readonly cantidadAutorizada: number;
  }[];
}

export interface DatosDeAutorizacion {
  readonly autorizacionId: string;
  readonly presupuestoVersion: number;
  readonly presupuestoHuella: string;
  readonly resultado: Resultado;
  readonly lineasAutorizadas: readonly string[];
  readonly lineasRechazadas: readonly string[];
  readonly autorizo: string;
  readonly medio: Medio;
  readonly evidenciaArchivoId?: string;
  readonly observaciones?: string;
  readonly corrigeId?: string;
  readonly motivoCorreccion?: string;
  readonly version: number;
}

export interface AutorizacionRegistrada {
  readonly autorizacion: Autorizacion;
  readonly ordenEstado: string;
  readonly totalAutorizado?: number;
  readonly lineas: readonly {
    readonly lineaId: string;
    readonly estado: string;
    readonly autorizada: number;
    readonly noRequerida: number;
    readonly reservada: number;
    readonly porSurtir: number;
  }[];
  readonly advertencias: readonly { readonly codigo: string; readonly mensaje: string }[];
  readonly version: number;
}

export interface CalculoDeVersion {
  readonly version: number;
  readonly lineas: readonly string[];
  readonly moneda: string;
  readonly total: number;
}

export const ENTIDAD_HALLAZGO = 'tal_hallazgo';
export const ENTIDAD_EVIDENCIA_DE_AUTORIZACION = 'tal_orden_autorizacion';
