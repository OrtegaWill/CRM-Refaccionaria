/**
 * Contratos de autorizaciones tal como los fija SPEC-CORE-002 §5.1 (IT-020) y la respuesta 428 de
 * catalogo-api §1. Los enumerados viajan en camelCase; las fechas, en ISO 8601 con zona.
 */

/** Unidad del valor solicitado y del límite (SPEC-CORE-002 §5.1, precisión 4). */
export type UnidadDeValor = 'porcentaje' | 'importe' | 'cantidad';

export type EstadoAutorizacion = 'pendiente' | 'aprobada' | 'rechazada' | 'vencida' | 'usada';

/** Un dato de lo que se autoriza, ya en palabras («Producto», «Balata delantera»). Nunca trae costo ni margen. */
export interface DetalleDeAutorizacion {
  readonly etiqueta: string;
  readonly valor: string;
}

export interface PersonaRef {
  readonly id: string;
  readonly nombre: string;
}

/** Elemento de `GET /core/autorizaciones` y de `GET /core/autorizaciones/{id}`. */
export interface Autorizacion {
  readonly id: string;
  readonly accion: string;
  readonly documentoTipo: string;
  readonly documentoId: string;
  /** Nulo cuando la solicitud es reservada y quien la lee fue quien la pidió sin poder autorizarla (DEC-153). */
  readonly valorSolicitado: number | null;
  readonly unidad?: UnidadDeValor | null;
  readonly motivo?: string | null;
  /** Una frase que dice qué se autoriza (DEC-137, IT-034). Sin ella, un texto genérico. */
  readonly descripcion?: string | null;
  readonly detalles?: readonly DetalleDeAutorizacion[] | null;
  /** `true` si aprobar o rechazar exige motivo (422 `core.autorizacion.motivo_requerido`). */
  readonly motivoRequerido?: boolean | null;
  readonly solicitante: PersonaRef;
  readonly estado: EstadoAutorizacion;
  readonly solicitadaEn: string;
  readonly venceEn: string;
  /** Solo si ya se resolvió. */
  readonly resueltaEn?: string | null;
  readonly autorizador?: PersonaRef | null;
  readonly autoautorizada?: boolean | null;
}

/** Cuerpo del 428 `requiere-autorizacion` (catalogo-api §1). */
export interface SolicitudDeAutorizacion {
  readonly tipo: 'requiere-autorizacion';
  readonly solicitudId: string;
  readonly accion: string;
  readonly motivoRequerido: boolean;
  readonly descripcion?: string | null;
  readonly detalles?: readonly DetalleDeAutorizacion[] | null;
  /** Ausentes cuando la solicitud es reservada: quien corta sin poder autorizar no lee ningún importe (DEC-153). */
  readonly valorSolicitado?: number;
  readonly unidad?: UnidadDeValor | null;
  readonly limiteUsuario?: number;
  /** `true`: otra persona debe autorizar y quien pidió no ve valor, límite, formas ni detalles (DEC-153). */
  readonly reservada?: boolean;
}

export interface CredencialesDeAutorizador {
  readonly nombreAcceso: string;
  readonly contrasena: string;
}

/** Cuerpo de `POST /core/autorizaciones/{id}/aprobar` y `/rechazar`. */
export interface CuerpoDeResolucion {
  readonly motivo?: string;
  readonly credenciales?: CredencialesDeAutorizador;
}

/** Lo que dice el diálogo de autorización: autorizó aquí (con el id para reenviar), esperará o canceló. */
export type DecisionDeAutorizacion =
  | { readonly decision: 'autorizada'; readonly autorizacionId: string }
  | { readonly decision: 'pendiente' }
  | { readonly decision: 'cancelada' };

/**
 * Lo que la aplicación entrega al interceptor para hablar con la persona: el diálogo del 428 y la
 * oferta de volver a pedir cuando la autorización ya no sirve (422 `no_valida`). Se registra con
 * `PRESENTADOR_DE_AUTORIZACION`; el componente se carga de forma diferida.
 */
export interface PresentadorDeAutorizacion {
  abrirDialogo(solicitud: SolicitudDeAutorizacion): Promise<DecisionDeAutorizacion>;
  /** `true` si la persona quiere volver a pedir la autorización. */
  ofrecerVolverAPedir(): Promise<boolean>;
}
