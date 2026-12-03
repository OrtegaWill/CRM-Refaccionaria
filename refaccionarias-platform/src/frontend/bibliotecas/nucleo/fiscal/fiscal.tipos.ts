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
  readonly cola: {
    readonly detenida: boolean;
    readonly motivo?: string | null;
    readonly pendientes: number;
    readonly porConfirmar: number;
    readonly masAntiguaEn?: string | null;
  };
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

/** Las listas de configuración llegan sin paginar. */
export interface Lista<T> {
  readonly datos: readonly T[];
}
