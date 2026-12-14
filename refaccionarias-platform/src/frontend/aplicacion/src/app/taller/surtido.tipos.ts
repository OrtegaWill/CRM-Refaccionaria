/** Contrato de surtido, sustitución y cancelación (SPEC-TAL-003 §6.1 punto 4, SPEC-TAL-004 §6.1 punto 9). Sin precios. */

export interface SurtidoDeLinea {
  readonly lineaId: string;
  readonly estado: string;
  readonly autorizada: number;
  readonly consumida: number;
  readonly noRequerida: number;
  readonly pendiente: number;
  readonly reservada: number;
  readonly porSurtir: number;
}

/** `GET /ordenes/{id}/lineas`: todas las líneas de la orden, sin precios, importes ni costos. */
export interface LineaDeOrden {
  readonly lineaId: string;
  readonly numero: number;
  readonly tipo: 'refaccion' | 'manoObra' | 'concepto';
  readonly codigo: string;
  readonly descripcion: string;
  readonly unidadMedida: string;
  readonly almacenId: string | null;
  readonly estado: string;
  readonly presupuestada: number;
  readonly autorizada: number;
  readonly reservada: number;
  readonly porSurtir: number;
  readonly entregada: number;
  readonly consumida: number;
  readonly devuelta: number;
  readonly noRequerida: number;
  readonly cobrada: number;
  readonly sustituyeAId: string | null;
  readonly sustitutas: readonly string[];
}

export interface PendienteDeSurtir {
  readonly ordenId: string;
  readonly folio: string;
  readonly estadoOrden: string;
  readonly unidad: { readonly identificador: string; readonly descripcion: string | null };
  readonly tecnicoResponsable: { readonly id: string; readonly nombre: string } | null;
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly descripcion: string;
  readonly unidadMedida: string;
  readonly almacenId: string | null;
  readonly autorizada: number;
  readonly consumida: number;
  readonly noRequerida: number;
  readonly pendiente: number;
  readonly reservada: number;
  readonly porSurtir: number;
  readonly disponible: number | null;
  readonly solicitadaEn: string | null;
  readonly nota: string | null;
}

export interface ConsultaDePendientes {
  readonly pagina: number;
  readonly tamano: number;
  readonly q?: string;
  readonly ordenId?: string;
  readonly solicitadas?: boolean;
}

export interface EntregaDeRefaccion {
  readonly id: string;
  readonly lineaId: string;
  readonly sentido: 'entrega' | 'devolucion';
  readonly cantidad: number;
  readonly tecnicoId: string;
  readonly entregaOriginalId: string | null;
  readonly motivo: string | null;
  readonly condicion: string | null;
  readonly nota: string | null;
  readonly creadoEn: string;
}

export interface Entregar {
  readonly entregaId: string;
  readonly cantidad: number;
  readonly tecnicoId: string;
  readonly nota?: string;
}

export interface Devolver {
  readonly devolucionId: string;
  readonly entregaOriginalId: string;
  readonly cantidad: number;
  readonly motivo: string;
  readonly condicion: string;
  readonly reponer: boolean;
  readonly tecnicoId: string;
  readonly almacenDestinoId?: string;
  readonly nota?: string;
}

/** `POST /ordenes/{id}/reingresos` (SPEC-TAL-004 §6.1 punto 9): la pieza que vuelve después del cierre. */
export interface Reingresar {
  readonly reingresoId: string;
  readonly lineaId: string;
  readonly entregaOriginalId: string;
  readonly cantidad: number;
  readonly condicion: string;
  readonly motivo: string;
  readonly nota?: string;
  readonly almacenDestinoId?: string;
  readonly version: number;
}

export interface Reingreso {
  readonly reingresoId: string;
  readonly lineaId: string;
  readonly movimientoId: string | null;
  readonly cantidad: number;
  readonly consumida: number;
  readonly cobrada: number;
  readonly devuelta: number;
  readonly reingresable: number;
  readonly estadoOrden: string;
  readonly version: number;
}

export interface MovimientoDeRefaccion {
  readonly entregaId: string;
  readonly consumida: number;
  readonly pendiente: number;
  readonly estadoOrden: string;
  readonly version: number;
}

export interface SolicitudDeSurtido {
  readonly lineas: readonly SurtidoDeLinea[];
  readonly estadoOrden: string;
  readonly version: number;
}

export interface AjusteDeRequerido {
  readonly linea: SurtidoDeLinea;
  readonly estadoOrden: string;
  readonly version: number;
}

export interface Sustituir {
  readonly sustitucionId: string;
  readonly lineaNuevaId: string;
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly motivo: string;
  readonly version: number;
}

export interface Sustitucion {
  readonly heredaAutorizacion: boolean;
  readonly lineaNueva: {
    readonly id: string;
    readonly codigo: string;
    readonly descripcion: string;
    readonly cantidad: number;
    /** Solo viajan con `tal.importe.consultar`. */
    readonly precioAplicado?: number | null;
    readonly importe?: number | null;
  };
  readonly reservada: number;
  readonly porSurtir: number;
  readonly estadoOrden: string;
  readonly version: number;
}

export interface Reservas {
  readonly lineas: readonly {
    readonly lineaId: string;
    readonly reservada: number;
    readonly porSurtir: number;
  }[];
  readonly estadoOrden: string;
  readonly version: number;
}

export interface AsignacionDeOrden {
  readonly id: string;
  readonly papel: string;
  readonly tecnico: { readonly id: string; readonly nombre: string };
  readonly hasta: string | null;
}

export type Clasificacion = 'garantia' | 'cortesia' | 'cargoInterno';

export interface ConsumoPorClasificar {
  readonly lineaId: string;
  readonly cantidad: number;
  readonly clasificacion: Clasificacion;
  readonly motivo: string;
}

export interface ConsumosClasificados {
  readonly estadoOrden: string;
  readonly version: number;
}

/** Línea sin clasificar que devuelve el 422 `BR-TAL-017`. */
export interface LineaSinClasificar {
  readonly lineaId: string;
  readonly codigo: string;
  readonly consumida: number;
  readonly sinClasificar: number;
}
