/**
 * Contrato de FIN en la interfaz (IT-038). Copia de SPEC-FIN-001 §5.1 (DEC-132, DEC-133 y DEC-135), con el cuerpo del cobro de
 * `POST /pos/cobros` (`fin.abono`) y el de `POST /pos/reembolsos` (`tipo: "abono"`, SPEC-VEN-003 §5.1). Los importes llevan
 * dos decimales y la moneda va aparte (MXN en E1). **Todo saldo lo calcula el servidor**: ninguna petición lleva `saldo`,
 * `disponible` ni `saldoFavor`, y la pantalla no los recalcula.
 */

export interface Persona {
  readonly id: string;
  readonly nombre: string;
}

// ---- línea de crédito ----

export type EstadoDeLinea = 'activa' | 'cancelada';

export interface Vencido {
  readonly bloqueado: boolean;
  readonly documentos?: number;
  readonly importe: number;
  readonly diasMaximo?: number;
}

export interface LineaDeCredito {
  readonly terceroId: string;
  readonly tercero: Persona;
  readonly limite: number;
  readonly diasPlazo: number;
  readonly estado: EstadoDeLinea;
  readonly saldo: number;
  readonly disponible: number;
  /** `saldo > limite`: el límite se bajó después de vender. */
  readonly excedido: boolean;
  readonly vencido: Vencido;
  readonly version: number;
  readonly actualizadoEn: string;
}

/** `PUT`: la primera vez crea (201) y después actualiza (200) y exige `version`. Cancelar exige `motivo`. */
export interface DatosDeLineaDeCredito {
  readonly limite: number;
  readonly diasPlazo: number;
  readonly estado?: EstadoDeLinea;
  readonly motivo?: string;
  readonly version?: number;
}

// ---- documentos por cobrar ----

/** De dónde viene una partida de cartera (SPEC-FIN-001 §14.4): una venta o un saldo inicial del sistema anterior. */
export interface OrigenDeCartera {
  readonly origen?: 'venta' | 'saldoInicial';
  readonly referenciaAnterior?: string | null;
}

export type EstadoDeDocumento = 'abierto' | 'saldado' | 'cancelado';

export interface AplicacionDeDocumento {
  readonly id: string;
  readonly tipo: 'abono' | 'devolucion' | 'cancelacion' | 'saldoFavor' | 'reversa';
  readonly origenId: string;
  readonly importe: number;
  readonly creadoEn: string;
  readonly compensaAId?: string | null;
}

export interface DocumentoPorCobrar extends OrigenDeCartera {
  readonly id: string;
  readonly terceroId: string;
  /** Nulo en un saldo inicial: no viene de ninguna venta y no hay venta a la que ir (§14.4). */
  readonly documentoVentaId: string | null;
  readonly cargaId?: string | null;
  readonly partidaId?: string | null;
  readonly folio: string;
  readonly fechaDocumento: string;
  readonly importe: number;
  readonly saldo: number;
  readonly vence: string;
  readonly vencido: boolean;
  readonly diasVencido: number;
  readonly estado: EstadoDeDocumento;
  readonly sucursalId?: string;
  readonly aplicaciones?: readonly AplicacionDeDocumento[];
}

export interface ConsultaDePorCobrar {
  readonly pagina: number;
  readonly tamano: number;
  readonly terceroId?: string | null;
  readonly estado?: EstadoDeDocumento | null;
  readonly vencidos?: boolean | null;
  readonly desde?: string | null;
  readonly hasta?: string | null;
}

// ---- estado de cuenta ----

export type TipoDeMovimiento =
  'cargo' | 'abono' | 'devolucion' | 'cancelacion' | 'reversa' | 'saldoFavor';

export interface MovimientoDeCuenta {
  /** Solo llega en lo que viene de un saldo inicial (§14.4). */
  readonly origen?: 'saldoInicial';
  readonly fecha: string;
  /** `descuento`: el descuento por liquidación (SPEC-FIN-001 §15.6), en la columna `abono`; no es dinero. */
  readonly tipo: TipoDeMovimiento | 'descuento';
  readonly documento: { readonly id: string; readonly folio: string };
  readonly referencia?: string | null;
  readonly cargo: number;
  readonly abono: number;
  readonly saldo: number;
}

export interface DocumentoAbierto {
  readonly id: string;
  readonly folio: string;
  readonly fechaDocumento: string;
  readonly importe: number;
  readonly saldo: number;
  readonly vence: string;
  readonly diasVencido: number;
}

export interface EstadoDeCuenta {
  readonly tercero: Persona;
  readonly linea: {
    readonly limite: number;
    readonly diasPlazo: number;
    readonly estado: EstadoDeLinea;
  } | null;
  readonly moneda: string;
  readonly desde?: string | null;
  readonly hasta?: string | null;
  readonly saldoInicial: number;
  readonly movimientos: readonly MovimientoDeCuenta[];
  readonly saldoFinal: number;
  readonly documentosAbiertos: readonly DocumentoAbierto[];
  readonly saldoFavor: { readonly saldo: number };
  readonly vencido: { readonly bloqueado: boolean; readonly importe: number };
  readonly disponible: number;
}

// ---- abonos ----

export type Excedente = 'saldoFavor' | 'cambio';

/** El tipo del descuento por liquidación (SPEC-FIN-001 §15.2, R-DL-2). */
export type TipoDeDescuento = 'porcentaje' | 'monto';

/** El descuento que se pide al liquidar (§15.3): `valor` es el porcentaje o el importe, con dos decimales como máximo. */
export interface DescuentoSolicitado {
  readonly tipo: TipoDeDescuento;
  readonly valor: number;
}

/** El descuento por liquidación que se otorgó (§15.6): `importe` es lo descontado; no es dinero cobrado. */
export interface DescuentoDeAbono {
  readonly tipo: TipoDeDescuento;
  readonly valor: number;
  readonly importe: number;
  readonly saldoTotal: number;
  readonly autorizacionId?: string;
}

/**
 * Lo que un abono dejó en un documento. En `GET /fin/abonos` es una fila del libro con su `tipo` (`abono` es dinero,
 * `descuento` el descuento por liquidación: un documento liquidado con descuento sale dos veces). En la respuesta 201
 * es una por documento: `importe` es el dinero y `descuento` lo descontado (0 si no hubo).
 */
export interface AplicacionDeAbono {
  readonly documentoPorCobrarId: string;
  readonly folio?: string;
  readonly importe: number;
  readonly saldoDespues?: number;
  readonly tipo?: 'abono' | 'descuento';
  readonly descuento?: number;
}

export interface AplicacionSolicitada {
  readonly documentoPorCobrarId: string;
  readonly importe: number;
}

export interface Abono {
  readonly id: string;
  readonly folio: string;
  readonly terceroId: string;
  readonly tercero?: Persona;
  readonly importe: number;
  /** La moneda la manda el servidor (IT-045); si no viene, la de la empresa. */
  readonly moneda?: string;
  readonly aplicaciones: readonly AplicacionDeAbono[];
  readonly saldoFavor?: { readonly id: string; readonly importe: number } | null;
  readonly estado: 'vigente' | 'revertido';
  readonly reversa?: {
    readonly id: string;
    readonly motivo: string;
    readonly creadoEn: string;
  } | null;
  readonly registradoPor?: Persona;
  readonly creadoEn: string;
  /** La versión que exige la reversa (SPEC-FIN-001 §5.1, IT-285). El servidor la entrega siempre, en la lista y en la ficha. */
  readonly version: number;
  /** Solo si se liquidó con descuento (§15.6). `importe` del abono sigue siendo solo el dinero. */
  readonly descuento?: DescuentoDeAbono | null;
}

export interface ConsultaDeAbonos {
  readonly pagina: number;
  readonly tamano: number;
  readonly terceroId?: string | null;
  readonly desde?: string | null;
  readonly hasta?: string | null;
  readonly folio?: string | null;
}

/** Un pago del cuerpo de POS-001. */
export interface PagoDeAbono {
  readonly pagoId: string;
  readonly formaPagoId: string;
  readonly importe: number;
  readonly referencia?: string;
}

/**
 * `POST /pos/cobros` con `documentoTipo: "fin.abono"`. `documentoId` es el `abonoId`. Sin `aplicaciones`, el servidor aplica por
 * antigüedad; con ellas, exactamente lo indicado. El sobrante sin `excedente` es 422 `fin.abono.excede_adeudo`.
 * Con `descuento` (SPEC-FIN-001 §15.3) se liquida todo: sin `aplicaciones`, todos los documentos abiertos; con ellas, cada
 * `importe` es el saldo completo. Los pagos suman lo que queda por cobrar. `autorizacionId` (al nivel del cobro) lo agrega
 * el interceptor del 428 al reenviar.
 */
export interface CobroDeAbonoPeticion {
  readonly documentoTipo: 'fin.abono';
  readonly documentoId: string;
  readonly pagos: readonly PagoDeAbono[];
  readonly abono: {
    readonly terceroId: string;
    readonly aplicaciones?: readonly AplicacionSolicitada[];
    readonly excedente?: Excedente;
    readonly observaciones?: string;
    readonly descuento?: DescuentoSolicitado;
  };
  readonly autorizacionId?: string;
}

export interface AbonoRegistrado {
  readonly documentoTipo: string;
  readonly documentoId: string;
  readonly folio: string;
  readonly aplicado: number;
  readonly cambio: number;
  readonly pagos: readonly {
    readonly pagoId: string;
    readonly formaPagoId: string;
    readonly importe: number;
    readonly cambio: number;
  }[];
  readonly turnoId: string;
  readonly abono: {
    readonly id: string;
    readonly folio: string;
    readonly terceroId: string;
    /** El nombre del cliente al abonar: el que sale en el comprobante. */
    readonly terceroNombre: string;
    readonly importe: number;
    readonly aplicaciones: readonly AplicacionDeAbono[];
    readonly saldoFavor?: { readonly id: string; readonly importe: number } | null;
    readonly saldoRestanteDelCliente: number;
    readonly descuento?: DescuentoDeAbono | null;
  };
}

// ---- reversa de un abono (POST /pos/reembolsos, tipo "abono") ----

export interface PagoReembolsable {
  readonly pagoId: string;
  readonly formaPagoId: string;
  readonly descripcion: string;
  readonly importe: number;
  readonly cambio: number;
  readonly reembolsado: number;
  readonly reembolsable: number;
  readonly turnoId: string;
  readonly referencia?: string | null;
}

export interface PagosReembolsables {
  readonly pagos: readonly PagoReembolsable[];
  readonly turnoActual: { readonly abierto: boolean; readonly deDiaAnterior: boolean };
}

export interface ReembolsoDeAbono {
  readonly pagoId: string;
  readonly compensaAPagoId: string;
  readonly formaPagoId: string;
  readonly importe: number;
  readonly referencia?: string;
}

export interface ReversaDeAbonoPeticion {
  readonly tipo: 'abono';
  readonly abonoId: string;
  /** El identificador de la reversa, generado por la terminal. */
  readonly operacionId: string;
  readonly motivoId: string;
  readonly observaciones?: string;
  readonly reembolsos: readonly ReembolsoDeAbono[];
  readonly version?: number;
}

export interface ReversaDeAbonoRegistrada {
  readonly tipo: 'abono';
  readonly operacionId: string;
  readonly documentoId?: string;
  readonly folio?: string;
  readonly importeAReembolsar: number;
  readonly reembolsos: readonly ReembolsoDeAbono[];
  readonly turnoId: string;
  readonly resultado: {
    readonly abonoId: string;
    readonly estado: 'revertido';
    readonly importeRevertido: number;
    readonly documentosReabiertos: readonly {
      readonly documentoPorCobrarId: string;
      readonly saldo: number;
    }[];
  };
}

// ---- saldos a favor ----

export interface SaldoFavor {
  readonly id: string;
  readonly terceroId: string;
  readonly origen: { readonly tipo: string; readonly id: string };
  /** La referencia del sistema anterior, en un saldo a favor inicial (§14.4). */
  readonly referenciaAnterior?: string | null;
  readonly importe: number;
  readonly aplicado: number;
  readonly saldo: number;
  readonly estado: 'vigente' | 'agotado';
  readonly creadoEn: string;
}

export interface ListaDeSaldosFavor {
  readonly datos: readonly SaldoFavor[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
  readonly saldoTotal: number;
}

export interface ConsultaDeSaldosFavor {
  readonly pagina: number;
  readonly tamano: number;
  readonly terceroId: string;
  readonly conSaldo?: boolean | null;
}

/** Datos extra de los errores de abono, al nivel del error. */
export interface DatosDeExcedeAdeudo {
  readonly adeudo?: number;
  readonly sobrante?: number;
}
export interface DatosDeExcedeSaldo {
  readonly documentoPorCobrarId?: string;
  readonly saldo?: number;
}
/** `fin.abono.descuento_no_liquida` (§15.8): lo que calculó el servidor con los saldos bloqueados. */
export interface DatosDeDescuentoNoLiquida {
  readonly saldoTotal?: number;
  readonly descuento?: number;
  readonly aCobrar?: number;
}

// ---- saldos a favor de proveedor (IT-631; SPEC-FIN-002 §5.2, contrato de `SaldosFavorProveedor.cs`) ----

/** Una fila del libro del saldo a favor: la aplicación a un documento (`aplicacion`) o su reversa (`reversa`, con `compensaAId`). */
export interface AplicacionDeSaldoFavorProveedor {
  readonly id: string;
  readonly tipo: 'aplicacion' | 'reversa';
  readonly operacionId: string;
  readonly saldoFavorId: string;
  readonly documentoPorPagarId: string;
  readonly folioProveedor: string;
  readonly proveedorId: string;
  readonly importe: number;
  /** Los saldos de ahora, del servidor. */
  readonly saldoFavor: number;
  readonly saldoDocumento: number;
  readonly creadoEn: string;
  /** Solo en una `aplicacion`. */
  readonly estado?: 'vigente' | 'revertida';
  readonly compensaAId?: string;
  readonly reversaId?: string;
}

/** Saldo a favor de un proveedor (nace de una nota de crédito de Compras). Importe, aplicado y saldo son del servidor. */
export interface SaldoFavorProveedor {
  readonly id: string;
  readonly proveedorId: string;
  readonly proveedor: Persona;
  readonly origen: { readonly tipo: string; readonly id: string };
  readonly importe: number;
  readonly aplicado: number;
  readonly saldo: number;
  readonly estado: string;
  readonly sucursalId: string;
  readonly version: number;
  readonly creadoEn: string;
  /** Solo en el detalle (`GET /{id}`). */
  readonly aplicaciones?: readonly AplicacionDeSaldoFavorProveedor[];
}

export interface ConsultaDeSaldosFavorProveedor {
  readonly pagina: number;
  readonly tamano: number;
  readonly proveedorId?: string | null;
  readonly conSaldo?: boolean | null;
}

/** Cuerpo de `POST /fin/saldos-favor-proveedor/aplicar`. Ningún saldo viaja. */
export interface PeticionDeAplicarSaldoFavorProveedor {
  readonly operacionId: string;
  readonly saldoFavorId: string;
  readonly documentoPorPagarId: string;
  readonly importe: number;
}

/** Cuerpo de `POST /fin/saldos-favor-proveedor/aplicaciones/{id}/revertir`. Total: sin importe ni versión. */
export interface PeticionDeReversaDeSaldoFavorProveedor {
  readonly operacionId: string;
  readonly motivoId: string;
}

// ---- estado de cuenta del proveedor (IT-636; SPEC-FIN-002 §5.2, AC-V1B-17) ----

export type TipoDeMovimientoDeProveedor =
  'cargo' | 'pago' | 'saldoFavor' | 'cancelacion' | 'reversa';

export interface MovimientoDeCuentaProveedor {
  /** Instante en UTC (hora de alta del documento o de la fila del libro). */
  readonly fecha: string;
  /** El servidor puede agregar tipos: uno desconocido se enseña tal cual. */
  readonly tipo: TipoDeMovimientoDeProveedor | string;
  readonly documento: { readonly id: string; readonly folio: string };
  /** Folio del pago o, si no es un pago, el tipo de origen (`com.documento_proveedor`, …). */
  readonly referencia?: string | null;
  readonly cargo: number;
  readonly abono: number;
  /** Saldo corrido que dijo el servidor: la pantalla no lo recalcula. */
  readonly saldo: number;
}

export interface DocumentoAbiertoPorPagar {
  readonly id: string;
  readonly folioProveedor: string;
  readonly fechaDocumento: string;
  readonly importe: number;
  readonly saldo: number;
  readonly vence: string;
  readonly diasVencido: number;
  readonly fechaProgramada: string | null;
}

export interface EstadoDeCuentaProveedor {
  readonly proveedor: Persona;
  readonly moneda: string;
  readonly desde?: string | null;
  readonly hasta?: string | null;
  readonly saldoInicial: number;
  readonly movimientos: readonly MovimientoDeCuentaProveedor[];
  readonly saldoFinal: number;
  readonly documentosAbiertos: readonly DocumentoAbiertoPorPagar[];
  readonly saldosFavor: { readonly saldo: number };
}

/** Periodo como instantes (D1 de IT-636): el servidor compara `fecha >= desde` y `fecha < hasta`. */
export interface PeriodoDeEstadoDeCuentaProveedor {
  readonly desde?: string | null;
  readonly hasta?: string | null;
}
