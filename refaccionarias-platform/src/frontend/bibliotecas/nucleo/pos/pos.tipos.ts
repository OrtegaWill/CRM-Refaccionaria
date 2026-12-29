/**
 * Contrato de POS tal como lo fija SPEC-POS-001 §5.1 (IT-033; DEC-131, DEC-133, SC-015). Los importes llevan dos decimales y
 * viajan como números; los enumerados, en camelCase. Ninguna petición lleva empresa, sucursal, turno ni cajero: salen de la
 * sesión. Nada de esto es del giro (regla dura 2).
 */

import type { Pagina } from '../administracion/administracion.tipos';
import type {
  VentaConfirmada,
  ConfirmarVentaPeticion,
  LineaCalculada,
} from '../ventas/ventas.tipos';

export type TipoDeFormaDePago = 'efectivo' | 'electronico' | 'otro';

/** Una forma de pago del catálogo `formas-pago` de CORE. En `pagos[].formaPagoId` viaja la **clave** (SPEC-POS-001, T1). */
export interface FormaDePago {
  readonly id: string;
  readonly clave: string;
  readonly descripcion: string;
  readonly activo: boolean;
  readonly tipo?: TipoDeFormaDePago | null;
  readonly requiereReferencia?: boolean;
}

/** Un motivo de movimiento de caja: catálogo `motivos` con `tipo: "movimientoCaja"`. */
export interface MotivoDeCaja {
  readonly id: string;
  readonly clave: string;
  readonly descripcion: string;
  readonly activo: boolean;
  readonly tipo?: string | null;
}

export interface PersonaRef {
  readonly id: string;
  readonly nombre: string;
}

// ---- Cajas ----

export interface Caja {
  readonly id: string;
  readonly clave: string;
  readonly nombre: string;
  readonly dispositivoId: string | null;
  readonly activa: boolean;
  readonly turnoAbierto: boolean;
  readonly version: number;
}

export interface DatosDeCajaNueva {
  readonly clave: string;
  readonly nombre: string;
  readonly dispositivoId?: string;
}

/** `PUT`: la `clave` no se edita; solo lo que cambió y `version`. */
export interface CambioDeCaja {
  readonly nombre?: string;
  readonly dispositivoId?: string | null;
  readonly activa?: boolean;
  readonly version: number;
}

// ---- Turnos ----

export interface ImporteDeForma {
  readonly formaPagoId: string;
  readonly importe: number;
}

export interface ResumenDeTurno {
  readonly cobros: number;
  readonly pendientesCapturados: number;
  /** Solo con `pos.corte.autorizar_diferencia` o con el turno ya cerrado. La pantalla nunca lo guarda con el turno abierto. */
  readonly esperado?: readonly ImporteDeForma[];
}

export interface Turno {
  readonly id: string;
  readonly caja: { readonly id: string; readonly clave: string; readonly nombre: string };
  readonly cajero: PersonaRef;
  readonly estado: 'abierto' | 'cerrado';
  readonly abiertoEn: string;
  readonly fondoInicial: number;
  readonly cerradoEn?: string | null;
  readonly reaperturas: number;
  readonly deDiaAnterior: boolean;
  readonly resumen: ResumenDeTurno;
  readonly version: number;
}

export interface DatosDeTurnoNuevo {
  readonly cajaId: string;
  readonly fondoInicial: number;
}

export interface ConsultaDeTurnos {
  readonly pagina: number;
  readonly tamano: number;
  readonly estado?: 'abierto' | 'cerrado' | null;
  readonly cajaId?: string | null;
  readonly desde?: string;
  readonly hasta?: string;
}

// ---- Movimientos de caja ----

export type TipoDeMovimiento = 'entrada' | 'salida' | 'retiro';

export interface DatosDeMovimiento {
  readonly movimientoId: string;
  readonly tipo: TipoDeMovimiento;
  readonly importe: number;
  readonly motivoId: string;
  readonly observaciones?: string;
}

export interface MovimientoDeCaja {
  readonly id: string;
  readonly tipo: TipoDeMovimiento;
  readonly importe: number;
  readonly motivo: { readonly id: string; readonly descripcion: string };
  readonly observaciones?: string | null;
  readonly creadoPor: PersonaRef;
  readonly creadoEn: string;
}

// ---- Arqueo y corte ----

export interface DatosDeArqueo {
  readonly arqueoId: string;
  readonly declarado: readonly ImporteDeForma[];
}

/** Lo que recibe el cajero de un arqueo: nunca el esperado ni la diferencia con el turno abierto. */
export interface Arqueo {
  readonly id: string;
  readonly tipo: 'arqueo';
  readonly declaradoEn: string;
  readonly declarado: readonly ImporteDeForma[];
}

export interface DatosDeCorte {
  readonly corteId: string;
  readonly declarado: readonly ImporteDeForma[];
  readonly observaciones?: string;
  readonly autorizacionId?: string;
  /** Obligatorio al cortar el turno de otra persona (DEC-149; 422 `pos.turno.motivo_requerido`), hasta 300 caracteres. */
  readonly motivo?: string;
  readonly version: number;
}

export interface DiferenciaDeForma {
  readonly formaPagoId: string;
  readonly importe: number;
}

export interface Corte {
  readonly id: string;
  readonly tipo: 'corte';
  readonly estado: 'vigente' | 'anulado';
  readonly declarado: readonly ImporteDeForma[];
  readonly esperado: readonly ImporteDeForma[];
  readonly diferencia: readonly DiferenciaDeForma[];
  readonly diferenciaTotal: number;
  readonly tolerancia: number;
  readonly autorizacionId?: string | null;
  /** Quien hizo el corte: puede ser distinta de `turno.cajero` si lo cortó un supervisor (DEC-149). */
  readonly realizadoPor: PersonaRef;
  readonly realizadoEn: string;
  readonly declaraciones: number;
  /** Solo en el corte de un turno ajeno. */
  readonly motivo?: string | null;
}

export interface AdvertenciaDeCorte {
  readonly codigo: string;
  readonly cantidad?: number;
  readonly mensaje?: string;
}

export interface RespuestaDeCorte {
  readonly corte: Corte;
  readonly turno: Turno;
  readonly advertencias?: readonly AdvertenciaDeCorte[];
}

export interface DatosDeReapertura {
  readonly motivo: string;
  readonly version: number;
}

// ---- Cobro ----

/** Un renglón de `pagos` de la petición. `importe` es lo que la persona entrega: en efectivo puede ser más de lo que falta. */
export interface PagoPeticion {
  readonly pagoId: string;
  readonly formaPagoId: string;
  readonly importe: number;
  readonly referencia?: string;
}

/** `POST /pos/ventas`: el cuerpo de VEN más `pagos`. */
export interface VentaConCobroPeticion extends ConfirmarVentaPeticion {
  readonly pagos: readonly PagoPeticion[];
}

export interface PagoRegistrado {
  readonly pagoId: string;
  readonly formaPagoId: string;
  readonly importe: number;
  readonly cambio: number;
}

export interface VentaConCobro extends VentaConfirmada {
  readonly pagos: readonly PagoRegistrado[];
  readonly turnoId: string;
}

/** `POST /pos/cobros`. En E1 solo `ven.documento` (SPEC-POS-001, T9). */
export interface CobroPeticion {
  readonly documentoTipo: 'ven.documento';
  readonly documentoId: string;
  readonly pagos: readonly PagoPeticion[];
}

export interface CobroRegistrado {
  readonly documentoTipo: string;
  readonly documentoId: string;
  readonly folio: string;
  readonly aplicado: number;
  readonly cambio: number;
  readonly saldoPorPagar: number;
  readonly pagado: boolean;
  readonly pagos: readonly PagoRegistrado[];
  readonly turnoId: string;
}

/** `GET /pos/pagos/{pagoId}`: 200 es que el dinero ya está registrado. */
export interface PagoConsultado {
  readonly pagoId: string;
  readonly formaPagoId: string;
  readonly importe: number;
  readonly cambio: number;
  readonly documentoTipo: string;
  readonly documentoId: string;
  readonly estado?: string;
}

export interface PendienteDeCobro {
  readonly documentoTipo: string;
  readonly documentoId: string;
  readonly folio: string;
  readonly cliente: PersonaRef;
  readonly vendedor: PersonaRef;
  readonly total: number;
  readonly saldoPorPagar: number;
  readonly creadoEn: string;
  readonly origenTipo?: string;
  /** La moneda del documento, la que dice el servidor. */
  readonly moneda?: string;
}

/** Lo que el 422 de un documento ya cobrado dice al nivel del error (DEC-137, punto 3). */
export interface CobradoPor {
  readonly cobradoPor?: { readonly id?: string; readonly nombre?: string };
  readonly caja?:
    { readonly id?: string; readonly clave?: string; readonly nombre?: string } | string;
  readonly cobradoEn?: string;
  readonly saldoPorPagar?: number;
}

export interface ConsultaDePendientes {
  readonly pagina: number;
  readonly tamano: number;
  readonly q?: string;
  readonly desde?: string;
  readonly hasta?: string;
}

// ---- Venta en espera ----

export interface LineaEnEspera {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly cantidad: number;
  readonly precioManual?: number | null;
  readonly descuentoManual?: number | null;
  readonly cotizacionLineaId?: string | null;
}

export interface VentaEnEspera {
  readonly id: string;
  readonly etiqueta?: string | null;
  readonly clienteId?: string | null;
  readonly cliente?: PersonaRef | null;
  readonly cotizacionId?: string | null;
  readonly lineas: readonly LineaEnEspera[];
  readonly creadaPor: PersonaRef;
  readonly creadaEn: string;
}

export interface DatosDeVentaEnEspera {
  readonly id: string;
  readonly etiqueta?: string;
  readonly clienteId?: string;
  readonly cotizacionId?: string;
  readonly lineas: readonly {
    readonly lineaId: string;
    readonly conceptoId: string;
    readonly cantidad: number;
    readonly precioManual?: number;
    readonly descuentoManual?: number;
    readonly cotizacionLineaId?: string;
  }[];
}

// ---- Comprobante ----

export type FormatoDeComprobante = '58' | '80';

export interface LineaDeComprobante {
  readonly codigo?: string;
  readonly descripcion: string;
  readonly cantidad: number;
  readonly precioAplicado?: number;
  readonly importe: number;
}

export interface ComprobanteDeAbono {
  readonly id: string;
  readonly folio: string;
  readonly creadoEn: string;
  readonly terceroId: string;
  readonly terceroNombre: string;
  readonly importe: number;
  readonly cambio: number;
  readonly aplicaciones: readonly {
    readonly documentoPorCobrarId: string;
    readonly folio: string;
    readonly importe: number;
    readonly saldoDespues: number;
    /** Lo descontado a ese documento por liquidación (SPEC-FIN-001 §15.6); 0 o ausente si no hubo. */
    readonly descuento?: number;
  }[];
  readonly saldoRestanteDelCliente: number;
  /** Solo si el abono se liquidó con descuento. `importe` sigue siendo solo el dinero cobrado. */
  readonly descuento?: {
    readonly tipo: 'porcentaje' | 'monto';
    readonly valor: number;
    readonly importe: number;
    readonly saldoTotal: number;
    readonly autorizacionId?: string;
  } | null;
}

/** El anticipo tal como se guardó al cobrarlo (SPEC-POS-001 §5.1). `origen` es opaco: su id no es un folio. */
export interface ComprobanteDeAnticipo {
  readonly id: string;
  readonly folio: string;
  readonly creadoEn: string;
  readonly clienteId: string;
  readonly clienteNombre: string;
  readonly moneda: string;
  readonly importe: number;
  readonly cambio: number;
  readonly origen?: { readonly tipo: string; readonly id: string } | null;
}

export interface Comprobante {
  readonly esCopia: boolean;
  readonly formato?: FormatoDeComprobante;
  readonly empresa?: { readonly nombre?: string; readonly [k: string]: unknown } | null;
  readonly sucursal?: { readonly nombre?: string; readonly [k: string]: unknown } | null;
  /** Ausente en el comprobante de un abono: ese trae `abono` (SPEC-FIN-001 §5.1). */
  readonly documento?: {
    readonly folio: string;
    readonly creadoEn: string;
    readonly cliente: { readonly nombre: string };
    readonly moneda: string;
    readonly preciosConImpuesto: boolean;
    readonly lineas: readonly LineaDeComprobante[];
    readonly subtotal: number;
    readonly impuestos: number;
    readonly total: number;
    /** Copia de la unidad guardada en el documento (BR-VEN-007); se omite si no tiene. */
    readonly unidad?: { readonly identificador: string; readonly descripcion: string };
  };
  readonly pagos: readonly {
    readonly formaPagoId: string;
    readonly descripcion: string;
    readonly importe: number;
    readonly cambio: number;
    readonly referencia?: string | null;
  }[];
  readonly saldoPorPagar: number;
  /** El abono tal como se guardó al cobrarlo: el nombre del cliente es el de ese momento. */
  readonly abono?: ComprobanteDeAbono;
  readonly anticipo?: ComprobanteDeAnticipo;
  /** Dinero devuelto en caja, con importes negativos; solo viene si hubo. */
  readonly reembolsos?: readonly {
    readonly formaPagoId: string;
    readonly descripcion: string;
    readonly importe: number;
    readonly referencia?: string | null;
    /** Solo si se pidió `reembolso`: `false` es dinero de otra operación del mismo documento. */
    readonly deEstaOperacion?: boolean;
  }[];
  readonly cajero?: PersonaRef | null;
  readonly caja?: { readonly clave?: string; readonly nombre?: string } | null;
  /** Nombre comercial, aviso y pie: del negocio, pendientes (N10). Si no vienen no se inventan. */
  readonly leyendas?: readonly string[] | Readonly<Record<string, string | undefined>> | null;
}

export type { Pagina, LineaCalculada };
