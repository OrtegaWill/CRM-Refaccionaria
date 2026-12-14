/**
 * Contrato de VEN tal como lo fija SPEC-VEN-001 §6.1 (IT-033; DEC-131, DEC-133, SC-015). Los enumerados viajan en camelCase;
 * los importes llevan dos decimales y los precios unitarios y cantidades, cuatro. La pantalla **no decide dinero**: lo que
 * muestra y lo que manda como `totalEsperado` es lo que calculó el servidor. Nada de esto es del giro (regla dura 2).
 */

import type { Pagina } from '../administracion/administracion.tipos';

export type DecisionDeFaltante = 'venderDisponible' | 'quitar' | 'autorizarNegativo';

export type TipoDeDescuento =
  'ninguno' | 'cliente' | 'producto' | 'categoria' | 'volumen' | 'promocion' | 'manual';

/** Una línea de la petición de cálculo (`CalcularPreciosPeticion.lineas`). */
export interface LineaParaCalcular {
  readonly lineaId?: string;
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly almacenId?: string;
  /** Sustituye al precio de lista y excluye todo descuento (BR-VEN-004; N6). */
  readonly precioManual?: number;
  readonly descuentoManual?: number;
  readonly cotizacionLineaId?: string;
}

export interface CalcularPreciosPeticion {
  readonly clienteId?: string;
  readonly cotizacionId?: string;
  readonly lineas: readonly LineaParaCalcular[];
  readonly incluirExistencia?: boolean;
}

export interface UnidadDeLinea {
  readonly clave: string;
  readonly nombre: string;
}

export interface CandidatoDeDescuento {
  readonly tipo: TipoDeDescuento;
  readonly porcentaje: number;
  readonly aplicado: boolean;
  readonly motivoNoAplicado?: 'noEsElMayor' | 'fueraDeVigencia' | 'sobreTope';
}

export interface DescuentoElegido {
  readonly tipo: TipoDeDescuento;
  readonly porcentaje: number;
  readonly monto: number;
}

export interface ImpuestoDeLinea {
  readonly clave: string;
  readonly nombre: string;
  readonly tasa: number;
  readonly monto: number;
}

export interface AutorizacionRequerida {
  readonly accion: string;
  readonly valorSolicitado: number;
  readonly unidad: 'porcentaje' | 'importe' | 'cantidad';
  readonly limiteUsuario: number;
}

export interface AdvertenciaDeLinea {
  readonly codigo: string;
  readonly mensaje: string;
}

export interface LineaCalculada {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly tipo: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly unidad: UnidadDeLinea;
  readonly cantidad: number;
  readonly listaPrecioId?: string;
  readonly precioLista: number;
  /** De dónde salió el precio de lista: solo `sucursal` se marca en pantalla (SPEC-CAT-002 §5). */
  readonly origenPrecio?: 'empresa' | 'sucursal' | null;
  readonly descuentos?: readonly CandidatoDeDescuento[];
  readonly descuento: DescuentoElegido;
  readonly precioAplicado: number;
  readonly importeBruto: number;
  readonly base: number;
  readonly impuestos: readonly ImpuestoDeLinea[];
  /** Lo que paga el cliente por la línea. */
  readonly importe: number;
  readonly existencia?: { readonly almacenId: string; readonly disponible: number };
  readonly faltante?: { readonly cantidad: number };
  readonly requiereAutorizacion?: readonly AutorizacionRequerida[];
  readonly advertencias?: readonly AdvertenciaDeLinea[];
}

export interface TotalesDeCalculo {
  readonly subtotal: number;
  readonly descuentoTotal: number;
  readonly impuestos: number;
  readonly total: number;
}

export interface CalculoDePrecios {
  readonly fechaOperacion: string;
  readonly moneda: string;
  readonly preciosConImpuesto: boolean;
  readonly lineas: readonly LineaCalculada[];
  readonly totales: TotalesDeCalculo;
}

/** Una línea de la confirmación (`ConfirmarVentaPeticion.lineas`). Una autorización por tipo de excepción viaja como `autorizacionId` en la raíz (la agrega el interceptor del 428; DEC-137, punto 1). */
export interface LineaDeVenta {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly almacenId?: string;
  readonly precioManual?: number;
  readonly descuentoManual?: number;
  readonly faltante?: DecisionDeFaltante;
  readonly cotizacionLineaId?: string;
}

export interface ConfirmarVentaPeticion {
  readonly documentoId: string;
  readonly clienteId?: string;
  readonly cotizacionId?: string;
  readonly lineas: readonly LineaDeVenta[];
  /** El total que la persona vio: el del servidor (SPEC-VEN-001 §6.1, paso 5). Nunca un precio ni un descuento calculados aquí. */
  readonly totalEsperado: number;
  readonly aCredito: boolean;
  readonly autorizacionCreditoId?: string;
  readonly observaciones?: string;
  /** La unidad del cliente (SPEC-VEN-004 §5): obligatoria si el cliente la exige (422 `ven.unidad.requerida`). Solo viaja si se eligió. */
  readonly unidadId?: string;
}

/** `VentaConfirmadaRespuesta` (201 de `POST /ven/documentos` y, con pagos y turno, de `POST /pos/ventas`). */
export interface VentaConfirmada {
  readonly id: string;
  readonly folio: string;
  readonly estado: 'confirmado';
  readonly moneda: string;
  readonly preciosConImpuesto: boolean;
  readonly subtotal: number;
  readonly descuentoTotal: number;
  readonly impuestos: number;
  readonly total: number;
  readonly aCredito: boolean;
  readonly importeACredito: number;
  readonly importePagado: number;
  readonly cambio: number;
  readonly saldoPorPagar: number;
  readonly lineas: readonly {
    readonly lineaId: string;
    readonly cantidad: number;
    readonly importe: number;
  }[];
  readonly version: number;
}

/** Una línea con faltante en el 422 `BR-VEN-003` (`lineas` va al nivel del error). */
export interface LineaConFaltante {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly solicitada: number;
  readonly disponible: number;
  readonly almacenId?: string;
}

// ---- Consulta ----

export interface PersonaDeDocumento {
  readonly id: string;
  readonly nombre: string;
}

export interface ElementoDeDocumento {
  readonly id: string;
  readonly folio: string;
  readonly estado: 'confirmado' | 'cancelado';
  readonly cliente: PersonaDeDocumento;
  readonly vendedor: PersonaDeDocumento;
  readonly total: number;
  readonly saldoPorPagar: number;
  readonly aCredito: boolean;
  readonly creadoEn: string;
}

export interface LineaDeDetalle {
  readonly id: string;
  readonly conceptoId: string;
  readonly tipo: string;
  readonly codigo: string;
  readonly descripcion: string;
  readonly unidad: UnidadDeLinea;
  readonly cantidad: number;
  readonly precioLista: number;
  readonly origenPrecio?: 'empresa' | 'sucursal' | null;
  readonly descuento: DescuentoElegido;
  readonly precioAplicado: number;
  readonly base: number;
  readonly impuestos: readonly ImpuestoDeLinea[];
  readonly importe: number;
  /** Solo con `cat.costo.consultar`: sin el permiso se omiten, no vienen en `null`. */
  readonly costoUnitario?: number;
  readonly margen?: number;
  readonly almacenId?: string;
  readonly surtidaPorOrigen?: boolean;
  readonly cantidadDevuelta?: number;
  readonly autorizaciones?: readonly {
    readonly accion: string;
    readonly autorizacionId: string;
    readonly autorizador: PersonaDeDocumento;
    readonly heredada: boolean;
  }[];
}

export interface DocumentoDetalle {
  readonly id: string;
  readonly folio: string;
  readonly estado: 'confirmado' | 'cancelado';
  readonly clase?: string;
  readonly origen?: { readonly tipo: string; readonly id: string };
  readonly cliente: PersonaDeDocumento;
  readonly vendedor: PersonaDeDocumento;
  readonly turnoId?: string;
  readonly moneda: string;
  readonly preciosConImpuesto: boolean;
  readonly subtotal: number;
  readonly descuentoTotal: number;
  readonly impuestos: number;
  readonly total: number;
  readonly aCredito: boolean;
  readonly importeACredito: number;
  readonly saldoPorPagar: number;
  readonly lineas: readonly LineaDeDetalle[];
  /** Con `estado: "cancelado"`: lo que permite saber, tras una respuesta perdida, que esa cancelación se registró (VEN-003, T10). */
  readonly cancelacion?: {
    readonly id: string;
    readonly motivo?: string;
    readonly canceladoEn?: string;
  } | null;
  /** Lo devuelto hasta ahora; `total` es verdadero si todas las líneas están devueltas por completo (VEN-003, T10). */
  readonly devuelto?: { readonly importe: number; readonly total: boolean } | null;
  /** La copia de la unidad del cliente guardada con el documento (SPEC-VEN-004, IT-598); nula sin unidad. */
  readonly unidad?: UnidadDelDocumento | null;
  readonly version: number;
  readonly creadoEn: string;
}

/** `UnidadDelDocumento`: la unidad copiada al confirmar (identificador y descripción de ese momento). */
export interface UnidadDelDocumento {
  readonly id: string;
  readonly identificador: string;
  readonly descripcion: string;
}

export interface ConsultaDeDocumentos {
  readonly pagina: number;
  readonly tamano: number;
  readonly folio?: string;
  readonly clienteId?: string;
  readonly estado?: 'confirmado' | 'cancelado' | null;
  readonly desde?: string;
  readonly hasta?: string;
  readonly pendienteDeCobro?: boolean;
  readonly aCredito?: boolean;
}

// ---- Consumos por unidad (SPEC-VEN-004 §5; IT-608, IT-620) ----

/** `GET /ven/consumos-por-unidad`: cliente, `desde` y `hasta` (días locales `AAAA-MM-DD`, incluidos) obligatorios; unidad opcional. */
export interface ConsultaDeConsumosPorUnidad {
  readonly pagina: number;
  readonly tamano: number;
  readonly clienteId: string;
  readonly unidadId?: string;
  readonly desde: string;
  readonly hasta: string;
}

/**
 * Un documento confirmado con unidad. `importe` = total menos lo devuelto. `saldoPorPagar` es el de VEN y `saldoACredito`
 * el adeudo en FIN, nulo si no es a crédito o FIN no está. Sin costo ni margen.
 */
export interface ConsumoPorUnidad {
  readonly documentoId: string;
  readonly folio: string;
  /** Día local del documento (`AAAA-MM-DD`). */
  readonly fecha: string;
  /** La copia guardada con el documento, no la unidad actual de TER. */
  readonly unidad: UnidadDelDocumento;
  readonly total: number;
  readonly importeDevuelto: number;
  readonly importe: number;
  readonly aCredito: boolean;
  readonly saldoPorPagar: number;
  readonly saldoACredito: number | null;
}

/** Totales de todo el filtro (no de la página). Sin total de saldos. */
export interface TotalesDeConsumos {
  readonly documentos: number;
  readonly importe: number;
}

export interface PaginaDeConsumosPorUnidad extends Pagina<ConsumoPorUnidad> {
  readonly totales: TotalesDeConsumos;
}

// ---- Reglas de descuento ----

export type TipoDeRegla = 'producto' | 'categoria' | 'volumen' | 'promocion';

export interface ReglaDeDescuento {
  readonly id: string;
  readonly tipo: TipoDeRegla;
  readonly nombre: string;
  readonly conceptoId?: string | null;
  readonly categoriaId?: string | null;
  readonly cantidadMinima?: number | null;
  readonly porcentaje: number;
  readonly vigenteDesde: string;
  readonly vigenteHasta?: string | null;
  readonly activa: boolean;
  readonly version: number;
}

export interface DatosDeReglaNueva {
  readonly tipo: TipoDeRegla;
  readonly nombre: string;
  readonly conceptoId?: string;
  readonly categoriaId?: string;
  readonly cantidadMinima?: number;
  readonly porcentaje: number;
  readonly vigenteDesde: string;
  readonly vigenteHasta?: string;
  readonly activa?: boolean;
}

/** `PUT`: solo lo que cambió, y `version` (409 `core.version_obsoleta` si es vieja). */
export interface CambioDeRegla {
  readonly nombre?: string;
  readonly conceptoId?: string | null;
  readonly categoriaId?: string | null;
  readonly cantidadMinima?: number | null;
  readonly porcentaje?: number;
  readonly vigenteDesde?: string;
  readonly vigenteHasta?: string | null;
  readonly activa?: boolean;
  readonly version: number;
}

export interface ConsultaDeReglas {
  readonly pagina: number;
  readonly tamano: number;
  readonly tipo?: TipoDeRegla | null;
  readonly activa?: boolean | null;
  readonly vigenteEn?: string;
}

export type { Pagina };
