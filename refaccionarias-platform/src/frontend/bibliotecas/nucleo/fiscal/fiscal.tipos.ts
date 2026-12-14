/**
 * Contrato de configuración de FIS (SPEC-FIS-001 §6.1 puntos 6, 14 y 15). Ningún valor fiscal vive aquí: las claves del
 * SAT salen de los catálogos que carga el servidor. Ningún tipo de respuesta lleva llave, contraseña ni credencial.
 */

export type AmbienteFiscal = 'simulado' | 'pruebas' | 'produccion';

export interface Emisor {
  readonly rfc: string;
  readonly nombre: string;
  readonly regimenFiscal: string;
  readonly ambiente: AmbienteFiscal;
  readonly proveedor?: string | null;
  readonly colaDetenida: boolean;
  readonly colaMotivo?: string | null;
  /** Solo existencia y fecha por ambiente; la llave nunca llega (SPEC-FIS-002 §5.2). */
  readonly credenciales?: readonly CredencialConfigurada[];
  readonly version: number;
}

export interface DatosDeEmisor {
  readonly rfc: string;
  readonly nombre: string;
  readonly regimenFiscal: string;
  readonly ambiente: AmbienteFiscal;
  /** Ausente al dar de alta. */
  readonly version?: number;
}

export interface SucursalFiscal {
  readonly codigoPostal: string;
  readonly zonaHoraria: string;
  readonly version: number;
}

export interface DatosDeSucursalFiscal {
  readonly codigoPostal: string;
  readonly zonaHoraria: string;
  readonly version?: number;
}

export interface Certificado {
  readonly id: string;
  readonly numero: string;
  readonly rfc: string;
  readonly nombre: string;
  readonly vigenteDesde: string;
  readonly vigenteHasta: string;
  readonly estado: 'activo' | 'retirado';
  readonly version: number;
}

/** Lo que se sube. La contraseña viaja una vez y no se conserva en ningún lado. */
export interface SubidaDeCertificado {
  readonly cer: File;
  readonly key: File;
  readonly contrasena: string;
  /** Declaración expresa de que es un certificado de sello digital (T10). */
  readonly esDeSello: boolean;
}

export type CodigoDeFaltante =
  | 'emisor'
  | 'lugarExpedicion'
  | 'certificado'
  | 'proveedor'
  | 'catalogos'
  | 'formasPago'
  | 'impuestos';

export interface Faltante {
  readonly codigo: CodigoDeFaltante | (string & {});
  readonly mensaje: string;
}

export interface Preparacion {
  readonly lista: boolean;
  readonly faltantes: readonly Faltante[];
  readonly ambiente?: AmbienteFiscal | null;
  readonly proveedor?: string | null;
  readonly certificadoVence?: string | null;
  /** `fis.certificado_alerta_dias`; ausente si no hay parámetro. */
  readonly certificadoAlertaDias?: number | null;
  readonly cola: {
    readonly detenida: boolean;
    readonly motivo?: string | null;
    readonly pendientes: number;
    readonly porConfirmar: number;
    readonly masAntiguaEn?: string | null;
  };
  /** Plazo de la global, cola y certificado (punto 6). Ninguno impide facturar. */
  readonly avisos?: readonly AvisoFiscal[];
}

/** Cada código trae solo sus campos; `mensaje` viene siempre. */
export interface AvisoFiscal {
  readonly codigo: string;
  readonly mensaje: string;
  readonly desde?: string;
  readonly hasta?: string;
  readonly limite?: string;
  readonly vencido?: boolean;
  readonly documentos?: number;
  readonly total?: number;
  readonly comprobantes?: number;
  readonly masAntiguaEn?: string | null;
  readonly vigenteHasta?: string;
  readonly dias?: number;
}

export interface PropuestaDeGlobal {
  readonly periodicidad: string;
  readonly desde: string;
  readonly hasta: string;
  readonly cerrado: boolean;
  readonly documentos: number;
  readonly total: number;
  readonly partes: number;
  readonly formaPago?: string | null;
  readonly excluidos: readonly VentaExcluida[];
}

export interface VentaExcluida {
  readonly documentoId: string;
  readonly folio: string;
  readonly motivo: string;
}

export interface PeticionDeGlobal {
  readonly globalId: string;
  readonly desde: string;
  readonly hasta: string;
  readonly totalEsperado: number;
  readonly documentosEsperados: number;
}

export interface EmisionDeGlobal {
  readonly globalId: string;
  readonly yaExistia: boolean;
  readonly partes: readonly Comprobante[];
}

export interface VentaSinComprobante {
  readonly documentoId: string;
  readonly folio: string;
  readonly fechaLocal: string;
  readonly total: number;
  readonly motivo?: string | null;
}

export interface EntradaDeCola {
  readonly comprobanteId: string;
  readonly serie: string;
  readonly folio: string;
  readonly receptorNombre: string;
  readonly total: number;
  readonly operacion: string;
  readonly estado: string;
  readonly estadoComprobante: EstadoDeComprobante;
  readonly requiereAtencion: boolean;
  readonly atencionMotivo?: string | null;
  readonly intentos: number;
  readonly ultimaFalla?: string | null;
  readonly proximoEn: string;
  readonly enviadoEn?: string | null;
  readonly creadoEn: string;
}

export interface PaginaDeCola {
  readonly datos: readonly EntradaDeCola[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
  readonly detenida: boolean;
  readonly motivo?: string | null;
}

export interface ResumenDeCatalogos {
  readonly versionId: string;
  readonly nombreArchivo: string;
  readonly publicadoEn: string;
  readonly cargadoEn?: string | null;
  readonly catalogos: readonly { readonly catalogo: string; readonly filas: number }[];
}

/** Nombres de los catálogos del SAT que las pantallas consultan (punto 15). Son nombres, no claves. */
export type CatalogoSat =
  | 'c_FormaPago'
  | 'c_RegimenFiscal'
  | 'c_UsoCFDI'
  | 'c_ClaveProdServ'
  | 'c_ClaveUnidad'
  | 'c_ObjetoImp'
  | 'c_Impuesto'
  | 'c_TipoFactor'
  | 'c_CodigoPostal';

export interface ValorDeCatalogo {
  readonly catalogo: string;
  readonly clave: string;
  readonly descripcion: string;
  readonly vigenteDesde?: string | null;
  readonly vigenteHasta?: string | null;
}

export interface PaginaDeCatalogo {
  readonly datos: readonly ValorDeCatalogo[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

export type AlcanceDeClave = 'concepto' | 'categoria';

export interface ClaveConcepto {
  readonly alcance: AlcanceDeClave;
  readonly conceptoId?: string | null;
  readonly categoriaId?: string | null;
  readonly claveProducto: string;
  readonly claveUnidad?: string | null;
  readonly objetoImpuesto?: string | null;
  readonly validadaPor?: string | null;
  readonly validadaEn?: string | null;
  readonly version: number;
}

export interface DatosDeClaveConcepto {
  readonly alcance: AlcanceDeClave;
  readonly conceptoId?: string;
  readonly categoriaId?: string;
  readonly claveProducto: string;
  readonly claveUnidad: string | null;
  readonly objetoImpuesto: string | null;
  readonly version?: number;
}

export interface ClaveFaltante {
  readonly alcance: AlcanceDeClave;
  readonly conceptoId?: string | null;
  readonly categoriaId?: string | null;
  readonly campo: 'claveProducto' | 'claveUnidad' | 'objetoImpuesto';
  readonly clave: string;
  readonly motivo: 'vencida' | 'no_existe';
}

export interface UnidadFiscal {
  readonly unidadClave: string;
  readonly claveUnidad: string;
  readonly version: number;
}

export interface DatosDeUnidadFiscal {
  readonly unidadClave: string;
  readonly claveUnidad: string;
  readonly version?: number;
}

export interface ImpuestoFiscal {
  readonly impuestoClave: string;
  readonly tasa: number;
  readonly impuestoSat: string;
  readonly tipoFactor: string;
  readonly tasaOCuota?: number | null;
  readonly version: number;
}

export interface DatosDeImpuestoFiscal {
  readonly impuestoClave: string;
  readonly tasa: number;
  readonly impuestoSat: string;
  readonly tipoFactor: string;
  readonly tasaOCuota: number | null;
  readonly version?: number;
}

export type OrigenDeFormaDePago = 'forma' | 'saldoFavor' | 'anticipo';

export interface FormaPagoFiscal {
  readonly origen: OrigenDeFormaDePago;
  /** Vacía salvo con origen `forma`. */
  readonly formaClave: string;
  readonly claveSat: string;
  readonly version: number;
}

export interface DatosDeFormaPagoFiscal {
  readonly origen: OrigenDeFormaDePago;
  readonly formaClave: string;
  readonly claveSat: string;
  readonly version?: number;
}

export interface ReceptorFiscal {
  readonly terceroId: string;
  readonly rfc: string;
  readonly nombre: string;
  readonly regimenFiscal: string;
  readonly codigoPostal: string;
  readonly usoHabitual?: string | null;
  readonly correo?: string | null;
  readonly version: number;
}

export interface DatosDeReceptorFiscal {
  readonly rfc: string;
  readonly nombre: string;
  readonly regimenFiscal: string;
  readonly codigoPostal: string;
  readonly usoHabitual: string | null;
  readonly correo: string | null;
  readonly version?: number;
}

// ---- comprobantes (renglón D; formas de `LecturaDeComprobantes` y `SolicitarComprobante`) ----

export type TipoDeComprobante = 'ingreso' | 'global' | 'egreso';

/** Los estados del punto 4. */
export type EstadoDeComprobante =
  | 'pendiente'
  | 'porConfirmar'
  | 'timbrado'
  | 'rechazado'
  | 'descartado'
  | 'cancelacionEnProceso'
  | 'cancelado';

export interface Comprobante {
  readonly id: string;
  readonly tipo: TipoDeComprobante;
  readonly estado: EstadoDeComprobante;
  readonly requiereAtencion: boolean;
  readonly atencionMotivo?: string | null;
  readonly ambiente: AmbienteFiscal;
  readonly serie: string;
  readonly folio: string;
  /** Fecha local de expedición, sin zona. */
  readonly fecha: string;
  readonly uuid?: string | null;
  readonly timbradoEn?: string | null;
  readonly emisor: {
    readonly rfc: string;
    readonly nombre: string;
    readonly regimenFiscal: string;
    readonly lugarExpedicion: string;
  };
  readonly receptor: {
    readonly terceroId?: string | null;
    readonly rfc: string;
    readonly nombre: string;
    readonly regimenFiscal: string;
    readonly codigoPostal: string;
  };
  readonly usoCfdi: string;
  readonly formaPago?: string | null;
  readonly metodoPago?: string | null;
  readonly moneda: string;
  readonly subtotal: number;
  readonly descuento: number;
  readonly impuestos: number;
  readonly total: number;
  readonly documentos: readonly {
    readonly documentoId: string;
    readonly folio: string;
    readonly papel: string;
    readonly total: number;
    readonly activo: boolean;
  }[];
  readonly relacionados: readonly {
    readonly id: string;
    readonly uuid: string;
    readonly tipoRelacion: string;
  }[];
  readonly rechazo?: {
    readonly codigo: string;
    readonly mensaje?: string | null;
    readonly queHacer: string;
  } | null;
  readonly cancelacion?: {
    readonly motivo?: string | null;
    readonly estado: string;
    readonly solicitadaEn: string;
    readonly canceladoEn?: string | null;
    /** Por qué no procedió la cancelación pedida: el comprobante sigue `timbrado`. */
    readonly rechazo?: string | null;
    readonly sustitutoUuid?: string | null;
  } | null;
  readonly acciones: readonly string[];
  readonly version: number;
  readonly creadoEn: string;
}

export interface PaginaDeComprobantes {
  readonly datos: readonly Comprobante[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

export interface ConsultaDeComprobantes {
  readonly pagina: number;
  readonly tamano: number;
  readonly q?: string;
  readonly tipo?: TipoDeComprobante | '';
  readonly estado?: EstadoDeComprobante | '';
  readonly requiereAtencion?: boolean;
  /** Instantes ISO 8601. */
  readonly desde?: string;
  readonly hasta?: string;
}

/**
 * `POST /comprobantes`. `receptorTerceroId` solo se manda si el cliente de la venta es el «público en general» (F15);
 * `versionReceptor` es la de los datos fiscales de ese receptor.
 */
export interface PeticionDeComprobante {
  readonly comprobanteId: string;
  readonly documentoId: string;
  readonly receptorTerceroId?: string;
  readonly usoCfdi: string;
  readonly formaPago?: string;
  readonly versionDocumento: number;
  readonly versionReceptor: number;
}

/**
 * `POST /comprobantes/consolidado` (SPEC-VEN-004 §5; IT-613): un comprobante por varios documentos del mismo cliente, a él
 * mismo como receptor. `documentoIds` en el orden en que se marcaron; máximo 100. `formaPago` solo si el servidor la pidió.
 */
export interface PeticionDeConsolidado {
  readonly comprobanteId: string;
  readonly clienteId: string;
  readonly documentoIds: readonly string[];
  readonly usoCfdi: string;
  readonly formaPago?: string;
}

/** 201 (nuevo, en `pendiente`) y 200 `yaExistia` unificados. */
export interface ResultadoDeFacturar {
  readonly yaExistia: boolean;
  readonly comprobante: Comprobante;
}

/** Los motivos que se eligen al cancelar (punto 13): el 01 es «Corregir y sustituir» y el 04 no está disponible. */
export type MotivoDeCancelacion = '02' | '03';

/** `POST /comprobantes/{id}/cancelar`. `version` es la del comprobante. La autorización la agrega el interceptor del 428. */
export interface PeticionDeCancelacion {
  readonly cancelacionId: string;
  readonly motivo: MotivoDeCancelacion;
  readonly observaciones: string;
  readonly version: number;
}

/** `POST /comprobantes/{id}/sustituir`. `comprobanteId` es el del sustituto; `version`, la del original. */
export interface PeticionDeSustitucion {
  readonly comprobanteId: string;
  /** Solo si la venta fue a «público en general»; sin él, el sustituto conserva el receptor del original. */
  readonly receptorTerceroId?: string;
  readonly usoCfdi: string;
  readonly formaPago?: string;
  readonly observaciones: string;
  readonly version: number;
}

/** `POST /comprobantes/{id}/descartar`. */
export interface PeticionDeDescarte {
  readonly motivo: string;
  readonly version: number;
}

/** `POST /comprobantes/{id}/resolver` (punto 8, caso 4). `uuid` va solo con `timbrado`. */
export interface PeticionDeResolucion {
  readonly resultado: 'timbrado' | 'noTimbrado';
  readonly uuid?: string;
  readonly observaciones: string;
  readonly version: number;
}

/** Un egreso vivo que impide cancelar o sustituir (422 `fis.comprobante.con_relacionados`). */
export interface RelacionadoVivo {
  readonly id: string;
  readonly serie: string;
  readonly folio: string;
  readonly uuid?: string | null;
  readonly estado: EstadoDeComprobante;
}

/** `GET /documentos/{documentoId}`: si la venta está amparada y por cuál comprobante. */
export interface EstadoFiscalDeDocumento {
  readonly documentoId: string;
  readonly amparado: boolean;
  readonly comprobanteId?: string | null;
  readonly tipo?: TipoDeComprobante | null;
  readonly estado?: EstadoDeComprobante | null;
  readonly uuid?: string | null;
}

/** Lo que trae un 422 `BR-FIS-005`: líneas sin clave, o formas de pago sin correspondencia. */
export interface FaltanteDeClave {
  readonly linea?: number;
  readonly codigo?: string;
  readonly faltan?: readonly string[];
  readonly origen?: string;
  readonly forma?: string;
}

/** Las listas de configuración llegan sin paginar. */
export interface Lista<T> {
  readonly datos: readonly T[];
}

/** `POST /comprobantes/revisar` (SPEC-FIS-001 §6.1 punto 6): vista previa, no guarda nada. */
export interface PeticionDeRevision {
  readonly documentoId: string;
  readonly receptorTerceroId?: string;
  readonly usoCfdi?: string;
  readonly formaPago?: string;
}

export interface Impedimento {
  readonly codigo: string;
  readonly mensaje: string;
  readonly campo?: string | null;
  readonly lineas?: readonly FaltanteDeClave[] | null;
  readonly opciones?: readonly string[] | null;
  readonly comprobanteId?: string | null;
}

export interface ConceptoRevisado {
  readonly numero: number;
  readonly claveProdServ: string;
  readonly claveUnidad: string;
  readonly cantidad: number;
  readonly descripcion: string;
  readonly valorUnitario: number;
  readonly importe: number;
  readonly descuento: number;
}

export interface Revision {
  readonly puedeFacturar: boolean;
  readonly impedimentos: readonly Impedimento[];
  readonly formaPago?: string | null;
  readonly metodoPago?: string | null;
  readonly conceptos: readonly ConceptoRevisado[];
  readonly subtotal?: number | null;
  readonly descuento?: number | null;
  readonly impuestos?: number | null;
  readonly total?: number | null;
  readonly totalDocumento: number;
  readonly ajuste?: number | null;
}

// ---- proveedor de timbrado (IT-433; SPEC-FIS-002 §5.2) ----

/** Ambientes en los que se guarda una credencial: «simulado» no existe para el proveedor. */
export type AmbienteDeProveedor = 'pruebas' | 'produccion';

export interface CredencialConfigurada {
  readonly proveedor: string;
  readonly ambiente: AmbienteDeProveedor;
  readonly configurada: boolean;
  readonly actualizadaEn?: string | null;
}

/** Solo escritura: este cuerpo es lo único que lleva la llave y no se conserva tras enviarlo. */
export interface DatosDeProveedor {
  readonly proveedor: 'cfdiexpress';
  readonly ambiente: AmbienteDeProveedor;
  readonly credencial: { readonly llaveApi: string };
  readonly version?: number;
}

export interface ProveedorConfigurado {
  readonly proveedor: string;
  readonly ambiente: AmbienteDeProveedor;
  readonly configurada: boolean;
  readonly actualizadaEn: string;
  readonly version: number;
}

export type ResultadoDeLaPrueba = 'correcta' | 'cuentaDetenida' | 'noSeSabe';

export interface PruebaDeProveedor {
  readonly resultado: ResultadoDeLaPrueba;
  readonly mensaje: string;
}
