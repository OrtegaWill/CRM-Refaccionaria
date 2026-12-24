/**
 * Contratos de TER-001 tal como los fija SPEC-TER-001 §5.1 (IT-024). Los enumerados viajan en
 * camelCase y las fechas en ISO 8601 con zona. Nada lleva empresa ni sucursal: salen de la sesión.
 */

export type TipoPersona = 'fisica' | 'moral';
export type RolDeTercero = 'cliente' | 'proveedor' | 'prospecto';
export type EstadoDeTercero = 'activo' | 'inactivo';

export interface ContactoPrincipal {
  readonly id: string;
  readonly nombre: string;
  readonly telefono: string | null;
}

export interface Tercero {
  readonly id: string;
  readonly tipoPersona: TipoPersona;
  readonly nombre: string;
  readonly nombreComercial: string | null;
  readonly identificadorFiscal: string | null;
  readonly clasificacionId: string | null;
  readonly estado: EstadoDeTercero;
  readonly bloqueadoVentas: boolean;
  readonly bloqueadoCompras: boolean;
  readonly esPublicoGeneral: boolean;
  readonly incompleto: boolean;
  /** Clave del negocio que fija la importación (§14.2): solo lectura, no va en `POST` ni en `PUT`. */
  readonly claveExterna?: string | null;
  readonly roles: readonly RolDeTercero[];
  readonly contactoPrincipal: ContactoPrincipal | null;
  readonly version: number;
  readonly creadoEn: string;
}

export interface ConsultaDeTerceros {
  readonly pagina: number;
  readonly tamano: number;
  readonly q?: string;
  readonly rol?: RolDeTercero | null;
  readonly estado?: EstadoDeTercero | null;
  readonly clasificacionId?: string | null;
  readonly incompleto?: boolean | null;
  readonly bloqueado?: boolean | null;
}

/** Alta completa o rápida (`{ nombre, telefono }`, §6.2). */
export interface DatosDeTerceroNuevo {
  readonly tipoPersona?: TipoPersona;
  readonly nombre: string;
  readonly nombreComercial?: string;
  readonly identificadorFiscal?: string;
  readonly clasificacionId?: string;
  readonly roles?: readonly RolDeTercero[];
  readonly telefono?: string;
  readonly confirmaDistinto?: boolean;
}

export interface CambioDeTercero {
  readonly tipoPersona?: TipoPersona;
  readonly nombre?: string;
  readonly nombreComercial?: string | null;
  readonly identificadorFiscal?: string | null;
  readonly clasificacionId?: string | null;
  readonly version: number;
}

export type CriterioDeDuplicado = 'identificadorFiscal' | 'telefono' | 'nombre';

export interface Coincidencia {
  readonly tercero: {
    readonly id: string;
    readonly nombre: string;
    readonly identificadorFiscal: string | null;
    readonly roles: readonly RolDeTercero[];
    readonly estado: EstadoDeTercero;
  };
  readonly criterios: readonly CriterioDeDuplicado[];
}

export interface ConsultaDeDuplicados {
  readonly nombre?: string;
  readonly identificadorFiscal?: string;
  readonly telefono?: string;
  readonly excluirId?: string;
}

export interface Contacto {
  readonly id: string;
  readonly nombre: string;
  readonly puesto: string | null;
  readonly telefono: string | null;
  readonly telefonoAlterno: string | null;
  readonly correo: string | null;
  readonly preferenciaContacto: string | null;
  readonly esPrincipal: boolean;
  readonly consentimientoComunicaciones: boolean;
  readonly consentimientoEn: string | null;
  readonly activo: boolean;
  readonly version: number;
}

export interface DatosDeContacto {
  readonly nombre: string;
  readonly puesto?: string | null;
  readonly telefono?: string | null;
  readonly telefonoAlterno?: string | null;
  readonly correo?: string | null;
  readonly preferenciaContacto?: string | null;
  readonly esPrincipal?: boolean;
  readonly consentimientoComunicaciones?: boolean;
}

export type TipoDeDireccion = 'fiscal' | 'entrega' | 'cobranza';

export interface Direccion {
  readonly id: string;
  readonly tipo: TipoDeDireccion;
  readonly calle: string | null;
  readonly numeroExterior: string | null;
  readonly numeroInterior: string | null;
  readonly colonia: string | null;
  readonly municipio: string | null;
  readonly estado: string | null;
  readonly codigoPostal: string | null;
  readonly pais: string | null;
  readonly referencias: string | null;
  readonly activo: boolean;
  readonly version: number;
}

export type DatosDeDireccion = Omit<Direccion, 'id' | 'activo' | 'version'>;

export interface CondicionDeCliente {
  readonly listaPrecioId: string | null;
  readonly descuentoPorcentaje: number | null;
  readonly descuentoDesde: string | null;
  readonly descuentoHasta: string | null;
  /** Porcentaje (DEC-116, decisión 11). */
  readonly descuentoTope: number | null;
  readonly vendedorId: string | null;
  /**
   * El cliente exige la unidad en cada venta (SPEC-VEN-004, BR-VEN-014). Al guardar, omitirlo conserva la marca: solo
   * `true` o `false` explícitos la cambian (IT-598 D2).
   */
  readonly exigeUnidad?: boolean;
  readonly version: number;
}

export interface CondicionDeProveedor {
  readonly condicionesPago: string | null;
  readonly plazoEntregaDias: number | null;
  readonly monedaId: string | null;
  readonly version: number;
}

export interface Condiciones {
  readonly cliente: CondicionDeCliente | null;
  readonly proveedor: CondicionDeProveedor | null;
}

export interface CambioDeCondiciones {
  readonly cliente?: CondicionDeCliente;
  readonly proveedor?: CondicionDeProveedor;
  readonly motivo?: string;
}

export interface ElementoDeHistorial {
  readonly tipo: string;
  readonly id: string;
  readonly folio: string | null;
  readonly fecha: string;
  readonly resumen: string;
  readonly importe: number | null;
  readonly estado: string | null;
}

export interface SeccionDeHistorial {
  readonly modulo: string;
  readonly titulo: string;
  readonly total: number;
  readonly pagina: number;
  readonly tamano: number;
  readonly elementos: readonly ElementoDeHistorial[];
  /** `no-disponible`: el módulo falló; las demás secciones sí llegan. */
  readonly error?: string;
  /** `true` si su módulo está deshabilitado: la lectura histórica permanece, sin operaciones nuevas (D-12). */
  readonly soloLectura?: boolean;
}

export interface Historial {
  readonly tercero: { readonly id: string; readonly nombre: string };
  readonly secciones: readonly SeccionDeHistorial[];
}

export interface ClasificacionDeTercero {
  readonly id: string;
  readonly clave: string;
  readonly nombre: string;
  /** El servidor la manda en `activa` (SPEC-TER-001 §5.1). */
  readonly activa?: boolean;
  readonly version?: number;
}

/** Alta de una clasificación de cliente: clave y nombre. */
export interface DatosDeClasificacionDeTercero {
  readonly clave: string;
  readonly nombre: string;
}

/** Cambio de una clasificación de cliente; `activo` (no `activa`) desactiva o reactiva. */
export interface CambioDeClasificacionDeTercero {
  readonly nombre?: string;
  readonly activo?: boolean;
  readonly version: number;
}

export interface DatosDeTipoDeUnidad {
  readonly clave: string;
  readonly nombre: string;
  readonly medidaUso: MedidaDeUso;
}

export interface CambioDeTipoDeUnidad {
  readonly nombre?: string;
  readonly medidaUso?: MedidaDeUso;
  readonly activo?: boolean;
  readonly version: number;
}

export type MedidaDeUso = 'kilometros' | 'horas';
export type EstadoDeUnidad = 'activa' | 'baja';

export interface TipoDeUnidad {
  readonly id: string;
  readonly clave?: string;
  readonly nombre: string;
  readonly medidaUso?: MedidaDeUso;
  readonly activo?: boolean;
  readonly version?: number;
}

export interface Unidad {
  readonly id: string;
  readonly tipoUnidadId: string;
  readonly tipoUnidad: { readonly id: string; readonly nombre: string };
  readonly identificador: string;
  readonly descripcion: string | null;
  readonly medidaUso: MedidaDeUso;
  readonly lecturaUso: number | null;
  readonly estado: EstadoDeUnidad;
  readonly propietarioActual: {
    readonly terceroId: string;
    readonly nombre: string;
    readonly desde: string;
  };
  readonly version: number;
}

export interface ConsultaDeUnidades {
  readonly pagina: number;
  readonly tamano: number;
  readonly q?: string;
  readonly identificador?: string;
  readonly clienteId?: string | null;
  readonly tipoUnidadId?: string | null;
  readonly estado?: EstadoDeUnidad | 'todos' | null;
}

export interface DatosDeUnidadNueva {
  readonly tipoUnidadId: string;
  readonly identificador: string;
  readonly descripcion: string;
  readonly medidaUso?: MedidaDeUso;
  readonly lecturaUso?: number;
  readonly propietarioId: string;
}

export interface CambioDeUnidad {
  readonly tipoUnidadId?: string;
  readonly identificador?: string;
  readonly descripcion?: string | null;
  readonly medidaUso?: MedidaDeUso;
  readonly lecturaUso?: number;
  readonly estado?: EstadoDeUnidad;
  readonly version: number;
}

/** `POST /ter/unidades/{id}/cambiar-propietario` (SPEC-TER-001 §6.4). */
export interface DatosDeCambioDePropietario {
  readonly nuevoPropietarioId: string;
  readonly motivo?: string;
  readonly version: number;
}

export interface CambioDePropietarioHecho {
  readonly unidad: Unidad;
  readonly propietarioAnterior: {
    readonly terceroId: string;
    readonly desde: string;
    readonly hasta: string;
  };
  readonly propietarioNuevo: { readonly terceroId: string; readonly desde: string };
}

export interface PropietarioDeUnidad {
  readonly terceroId: string;
  readonly nombre: string;
  readonly desde: string;
  readonly hasta: string | null;
}

// ---- importación de clientes y proveedores (IT-203; SPEC-TER-001 §14.2) ----

export type EstadoDeImportacion = 'simulada' | 'procesando' | 'aplicada' | 'fallida';

/** Un error o una advertencia de una fila; `fila` es el renglón de la hoja (el encabezado es el 1). */
export interface ObservacionDeFila {
  readonly fila: number;
  readonly columna: string | null;
  readonly codigo: string;
  readonly mensaje: string;
}

export interface ImportacionDeTerceros {
  readonly id: string;
  readonly estado: EstadoDeImportacion;
  readonly nombreArchivo: string;
  readonly simular: boolean;
  /** SHA-256 del archivo, que aplicar debe devolver. */
  readonly huella?: string;
  readonly totalFilas: number;
  readonly filasCorrectas: number;
  readonly filasConError: number;
  readonly filasConAdvertencia: number;
  readonly tercerosCreados: number;
  readonly tercerosActualizados: number;
  readonly filasSinCambio: number;
  /** La lista de cargas no trae las listas por fila. */
  readonly errores?: readonly ObservacionDeFila[];
  readonly advertencias?: readonly ObservacionDeFila[];
  readonly totalErrores?: number;
  /** De 0 a 99 mientras corre; 100 al terminar. */
  readonly avance: number;
  readonly creadoPor: { readonly id: string; readonly nombre: string };
  readonly creadoEn: string;
  readonly aplicadaEn: string | null;
}

export interface EnvioDeImportacion {
  readonly archivo: File;
  readonly simular: boolean;
  readonly huella?: string;
  /** Lo elige la terminal para consultar el avance mientras la petición sigue abierta. */
  readonly id?: string;
}
