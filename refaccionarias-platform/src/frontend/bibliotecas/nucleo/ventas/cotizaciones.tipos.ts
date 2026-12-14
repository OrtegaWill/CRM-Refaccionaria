/**
 * Contrato de cotizaciones tal como lo fija SPEC-VEN-002 §5.1 (IT-042; DEC-133, DEC-139). Los enumerados viajan en
 * camelCase; los importes llevan dos decimales y los precios unitarios y cantidades, cuatro. La pantalla **no decide
 * dinero**: lo que muestra y lo que manda como `totalEsperado` es lo que calculó el servidor. Ninguna respuesta trae costo ni
 * margen. Nada de esto es del giro (regla dura 2): la unidad del cliente viaja como `unidadId`.
 */

import type {
  AdvertenciaDeLinea,
  CalculoDePrecios,
  DescuentoElegido,
  ImpuestoDeLinea,
  PersonaDeDocumento,
  UnidadDeLinea,
} from './ventas.tipos';

export type EstadoDeCotizacion = 'abierta' | 'convertida' | 'vencida' | 'perdida';

/**
 * El contexto de la búsqueda con que se armó la cotización (SPEC-VEN-002 §14.2). VEN no interpreta `tipo` ni `id`; `texto`
 * es la copia que entregó quien lo compuso y es lo único que se muestra.
 */
export interface ContextoDeBusqueda {
  readonly tipo: string;
  readonly id: string;
  readonly texto: string;
}

export interface LineaDeCotizacion {
  readonly id: string;
  readonly conceptoId: string;
  readonly tipo: string;
  readonly codigo: string;
  readonly descripcion: string;
  readonly unidad: UnidadDeLinea;
  readonly cantidad: number;
  readonly cantidadConvertida: number;
  /** `cantidad − cantidadConvertida`, calculado por el servidor. */
  readonly pendiente: number;
  readonly listaPrecioId?: string;
  readonly precioLista: number;
  readonly origenPrecio?: 'empresa' | 'sucursal' | null;
  readonly descuento: DescuentoElegido;
  readonly precioAplicado: number;
  readonly base: number;
  readonly impuestos: readonly ImpuestoDeLinea[];
  readonly importe: number;
  readonly autorizaciones?: readonly {
    readonly accion: string;
    readonly autorizacionId: string;
    readonly autorizador: PersonaDeDocumento;
  }[];
}

export interface Cotizacion {
  readonly id: string;
  readonly folio: string;
  readonly estado: EstadoDeCotizacion;
  readonly cliente: PersonaDeDocumento;
  readonly unidadId?: string | null;
  readonly contextoDeBusqueda?: ContextoDeBusqueda | null;
  /** Último día vigente, inclusive (fecha local de la empresa). */
  readonly vigenteHasta: string;
  readonly moneda: string;
  readonly preciosConImpuesto: boolean;
  readonly subtotal: number;
  readonly descuentoTotal: number;
  readonly impuestos: number;
  readonly total: number;
  readonly lineas: readonly LineaDeCotizacion[];
  readonly conversiones: readonly {
    readonly documentoId: string;
    readonly folio: string;
    readonly convertidaEn: string;
  }[];
  readonly perdida?: {
    readonly motivo: { readonly id: string; readonly descripcion: string };
    readonly comentario?: string | null;
  } | null;
  readonly observaciones?: string | null;
  readonly creadaPor: PersonaDeDocumento;
  readonly creadaEn: string;
  readonly version: number;
}

export interface ElementoDeCotizacion {
  readonly id: string;
  readonly folio: string;
  readonly estado: EstadoDeCotizacion;
  readonly cliente: PersonaDeDocumento;
  readonly total: number;
  readonly vigenteHasta: string;
  readonly creadaPor: PersonaDeDocumento;
  readonly creadaEn: string;
}

export interface ConsultaDeCotizaciones {
  readonly pagina: number;
  readonly tamano: number;
  readonly folio?: string;
  readonly clienteId?: string;
  readonly estado?: EstadoDeCotizacion | null;
  readonly porVencer?: boolean;
  readonly desde?: string;
  readonly hasta?: string;
  readonly creadaPor?: string;
}

/** Una línea del cuerpo de crear o editar: sin precios ni importes (los calcula el servidor). */
export interface LineaDeCotizacionNueva {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly precioManual?: number;
  readonly descuentoManual?: number;
}

export interface CrearCotizacionPeticion {
  readonly cotizacionId: string;
  readonly clienteId: string;
  readonly unidadId?: string;
  readonly contextoDeBusqueda?: ContextoDeBusqueda;
  readonly lineas: readonly LineaDeCotizacionNueva[];
  readonly totalEsperado: number;
  readonly observaciones?: string;
}

/** `PUT`: `lineas` reemplaza el conjunto completo; el resto va solo si cambió. */
export interface EditarCotizacionPeticion {
  readonly clienteId?: string;
  readonly unidadId?: string | null;
  /** Ausente no cambia; `null` lo borra; un objeto lo reemplaza completo. */
  readonly contextoDeBusqueda?: ContextoDeBusqueda | null;
  readonly lineas: readonly LineaDeCotizacionNueva[];
  readonly totalEsperado: number;
  readonly observaciones?: string | null;
  readonly version: number;
}

export interface ConvertirCotizacionPeticion {
  readonly lineas?: readonly { readonly cotizacionLineaId: string; readonly cantidad: number }[];
}

/** La preparación sin efecto de la venta: la terminal completa ids y `totalEsperado` y confirma por la venta. */
export interface CotizacionPreparada {
  readonly cotizacionId: string;
  readonly folio: string;
  readonly vigenteHasta: string;
  readonly venta: {
    readonly clienteId: string;
    readonly cotizacionId: string;
    readonly lineas: readonly {
      readonly conceptoId: string;
      readonly cantidad: number;
      readonly cotizacionLineaId: string;
    }[];
  };
  readonly calculo: CalculoDePrecios;
  readonly advertencias?: readonly AdvertenciaDeLinea[];
}

export interface PerderCotizacionPeticion {
  readonly motivoId: string;
  readonly comentario?: string;
  readonly version: number;
}

/** Un motivo del catálogo `motivos` de CORE (los valores son del negocio y no se siembran). */
export interface MotivoDeVentas {
  readonly id: string;
  readonly clave: string;
  readonly descripcion: string;
  readonly tipo: string;
  readonly activo?: boolean;
  readonly requiereObservaciones?: boolean;
}
