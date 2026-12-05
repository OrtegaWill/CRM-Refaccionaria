/**
 * Contrato de COM en la interfaz (IT-038). Copia de SPEC-COM-001 §5.1 (DEC-132, DEC-133 y DEC-135). Los enumerados viajan
 * en camelCase y las cantidades son decimales positivos. **El costo se omite** sin `cat.costo.consultar`: no viene en
 * `null`, y por eso `costoUnitario`, `importe`, `importeTotal`, `importeAFavor` y `costoPromedioResultante` son opcionales.
 * Los costos llevan cuatro decimales y los importes de línea, dos (T10).
 */

export interface Persona {
  readonly id: string;
  readonly nombre: string;
}

export type EstadoDeCompra = 'registrada' | 'parcial' | 'recibida' | 'cerrada' | 'cancelada';

export interface LineaDeCompra {
  readonly id: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly unidad: { readonly id?: string; readonly clave: string; readonly nombre: string };
  readonly cantidad: number;
  readonly recibida: number;
  readonly danada: number;
  readonly pendiente: number;
  readonly costoUnitario?: number;
  readonly importe?: number;
  readonly productoProveedorId?: string | null;
}

export type DestinoDeDanados = 'soloDiferencia' | 'noVendible';

export interface Compra {
  readonly id: string;
  readonly folio: string;
  readonly estado: EstadoDeCompra;
  readonly proveedor: Persona;
  readonly documentoProveedor: string;
  readonly fechaDocumento?: string | null;
  readonly almacenId?: string | null;
  readonly observaciones?: string | null;
  readonly moneda: string;
  readonly lineas: readonly LineaDeCompra[];
  readonly importeTotal?: number;
  readonly version: number;
  readonly creadoPor: Persona;
  readonly creadoEn: string;
  /** Solo en el detalle: a dónde va lo dañado en esta sucursal (`com.danados_destino`; sin valor, `soloDiferencia`). */
  readonly danadosDestino?: DestinoDeDanados;
}

export interface ConsultaDeCompras {
  readonly pagina: number;
  readonly tamano: number;
  readonly folio?: string | null;
  readonly proveedorId?: string | null;
  readonly estado?: EstadoDeCompra | null;
  readonly documentoProveedor?: string | null;
  readonly conceptoId?: string | null;
  readonly pendientesDeRecibir?: boolean | null;
  readonly desde?: string | null;
  readonly hasta?: string | null;
}

export interface LineaDeCompraNueva {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly costoUnitario: number;
  readonly productoProveedorId?: string;
}

export interface DatosDeCompraNueva {
  readonly compraId: string;
  readonly proveedorId: string;
  readonly documentoProveedor: string;
  readonly fechaDocumento?: string;
  readonly almacenId?: string;
  readonly observaciones?: string;
  readonly lineas: readonly LineaDeCompraNueva[];
  /** El cuerpo de una recepción: la compra y su recepción se registran en una sola transacción. */
  readonly recepcionInmediata?: CuerpoDeRecepcion;
}

/** `cancelar` y `cerrar` llevan motivo y la versión leída. */
export interface AccionDeCompra {
  readonly motivo: string;
  readonly version: number;
}

// ---- recepción ----

/**
 * Lo que llegó **en buen estado** (`cantidadRecibida`) y lo que llegó dañado (`cantidadDanada`). Una autorización por recibir
 * de más viaja como `autorizacionId` en la raíz del cuerpo, que es como la reenvía el interceptor (DEC-125); ver «Contrato por
 * confirmar» del reporte de IT-038.
 */
export interface LineaDeRecepcionNueva {
  readonly recepcionLineaId: string;
  readonly compraLineaId: string;
  readonly cantidadRecibida: number;
  readonly cantidadDanada: number;
  readonly almacenDanadosId?: string;
}

export interface CuerpoDeRecepcion {
  readonly recepcionId: string;
  readonly almacenId?: string;
  readonly observaciones?: string;
  readonly lineas: readonly LineaDeRecepcionNueva[];
}

export interface LineaDeRecepcion {
  readonly recepcionLineaId: string;
  readonly compraLineaId: string;
  readonly conceptoId: string;
  readonly codigo?: string;
  readonly nombre?: string;
  readonly cantidadRecibida: number;
  readonly cantidadDanada: number;
  readonly recepcionLineaOrigenId?: string | null;
  readonly recibidaAcumulada: number;
  readonly pendiente: number;
  readonly exceso: number;
  readonly movimientoId: string | null;
  readonly movimientoDanadosId?: string | null;
  readonly costoPromedioResultante?: number;
  readonly costoUnitario?: number;
}

export interface Recepcion {
  readonly id: string;
  readonly folio: string;
  readonly compraId: string;
  readonly compraFolio: string;
  readonly estadoCompra: EstadoDeCompra;
  readonly tipo?: 'recepcion' | 'correccion';
  readonly almacenId: string;
  readonly observaciones?: string | null;
  readonly lineas: readonly LineaDeRecepcion[];
  /** Correcciones y devoluciones que la afectan, solo en el detalle. */
  readonly correcciones?: readonly { readonly id: string; readonly folio?: string }[];
  readonly devoluciones?: readonly { readonly id: string; readonly folio?: string }[];
  readonly creadoPor: Persona;
  readonly creadoEn: string;
  readonly version: number;
}

export interface LineaDeCorreccion {
  readonly recepcionLineaId: string;
  readonly cantidadRecibidaCorrecta: number;
  readonly cantidadDanadaCorrecta: number;
}

/** Solo corrige hacia menos: para recibir más, una recepción nueva. */
export interface DatosDeCorreccion {
  readonly correccionId: string;
  readonly motivoId: string;
  readonly lineas: readonly LineaDeCorreccion[];
  readonly version: number;
}

// ---- devolución a proveedor ----

export type OrigenDeDevolucion = 'vendible' | 'danada';

export interface LineaDeDevolucionNueva {
  readonly devolucionLineaId: string;
  readonly recepcionLineaId: string;
  readonly cantidad: number;
  readonly origen: OrigenDeDevolucion;
  readonly almacenId?: string;
}

export interface DatosDeDevolucionNueva {
  readonly devolucionId: string;
  readonly recepcionId: string;
  readonly motivoId: string;
  readonly observaciones?: string;
  readonly lineas: readonly LineaDeDevolucionNueva[];
}

export interface LineaDeDevolucion {
  readonly devolucionLineaId: string;
  readonly recepcionLineaId: string;
  readonly cantidad: number;
  readonly movimientoId: string;
  readonly costoUnitario?: number;
  readonly importeAFavor?: number;
}

export interface Devolucion {
  readonly id: string;
  readonly folio: string;
  readonly recepcionId: string;
  readonly recepcionFolio: string;
  readonly compraId: string;
  readonly proveedor: Persona;
  readonly lineas: readonly LineaDeDevolucion[];
  /** Informativo hasta que existan cuentas por pagar (V1): no genera movimiento financiero. */
  readonly importeAFavor?: number;
  readonly creadoPor: Persona;
  readonly creadoEn: string;
}

export interface ConsultaDeDevoluciones {
  readonly pagina: number;
  readonly tamano: number;
  readonly proveedorId?: string | null;
  readonly desde?: string | null;
  readonly hasta?: string | null;
}

/** Lo que el 422 `BR-COM-003` dice por línea, al nivel del error. */
export interface TopeDeDevolucion {
  readonly recepcionLineaId: string;
  readonly recibida: number;
  readonly devuelta: number;
  readonly devolvible: number;
}

// ---- historial de costo ----

export interface CostoHistorial {
  readonly id: string;
  readonly proveedor: Persona;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly costoUnitario: number;
  readonly recepcion?: { readonly id: string; readonly folio: string; readonly compraId: string };
  readonly fecha: string;
  readonly corregido: boolean;
}

export interface ConsultaDeCostos {
  readonly pagina: number;
  readonly tamano: number;
  readonly proveedorId?: string | null;
  readonly conceptoId?: string | null;
  readonly desde?: string | null;
  readonly hasta?: string | null;
}

// ---- productos por proveedor (FR-COM-001; son de la empresa) ----

export interface ProductoProveedor {
  readonly id: string;
  readonly proveedorId: string;
  readonly proveedor: Persona;
  readonly conceptoId: string;
  /** `codigo` y `nombre` son los del concepto de CAT. */
  readonly codigo: string;
  readonly nombre: string;
  readonly codigoProveedor?: string | null;
  readonly esPrincipal: boolean;
  readonly activo: boolean;
  /** Se omite sin `cat.costo.consultar`, y cuando ese proveedor no tiene recepciones. */
  readonly ultimoCosto?: number;
  readonly version: number;
}

export interface ConsultaDeProductosProveedor {
  readonly pagina: number;
  readonly tamano: number;
  readonly proveedorId?: string | null;
  readonly conceptoId?: string | null;
  readonly q?: string | null;
  readonly activo?: boolean | null;
}

export interface DatosDeProductoProveedorNuevo {
  readonly proveedorId: string;
  readonly conceptoId: string;
  readonly codigoProveedor?: string;
  readonly esPrincipal?: boolean;
}

/** Solo lo que cambió, con `version`. Vaciar el código va como `null`. */
export interface CambioDeProductoProveedor {
  readonly codigoProveedor?: string | null;
  readonly esPrincipal?: boolean;
  readonly activo?: boolean;
  readonly version: number;
}
