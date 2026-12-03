/**
 * Tipos del contrato de AUT (IT-032; SPEC-AUT-001 §5.1, DEC-123, DEC-127). Los campos son los del contrato: lo que
 * este archivo no puede afirmar (porque §5.1 no lo fija) está marcado con «Por confirmar» y se lista en el reporte.
 */

export type Origen = 'plataforma' | 'empresa';
export type TipoOpcion = 'original' | 'equivalente' | 'generica';
/** `verificar` es una aplicación sin revisar (BR-AUT-007); `sinAplicacion` no se presenta como compatible. */
export type Compatibilidad = 'aplica' | 'verificar' | 'sinAplicacion' | 'sinVehiculo';
/** Por qué salió un renglón de la búsqueda (respuesta real del servidor, IT-054); un valor nuevo se muestra sin inventarle nombre. */
export type CoincidenciaDeBusqueda =
  | 'codigoInterno'
  | 'codigoSecundario'
  | 'numeroAlterno'
  | 'parteReferencia'
  | 'referenciaCruzada'
  | 'sinonimo'
  | 'texto'
  | (string & {});
export type RelacionDeCruce = 'equivalente' | 'sustituyeA' | 'sustituidoPor';

export interface MarcaDeVehiculo {
  readonly id: string;
  readonly clave: string;
  readonly nombre: string;
  readonly origen: Origen;
}
export interface ModeloDeVehiculo {
  readonly id: string;
  readonly marcaId: string;
  readonly nombre: string;
  readonly origen: Origen;
}
export interface Configuracion {
  readonly id: string;
  readonly modeloId: string;
  readonly anio: number;
  /** Puede venir vacío: nunca se rellena con otro motor (BR-AUT-002). */
  readonly motor: string | null;
  readonly region: string;
  readonly origen: Origen;
}
/** Descripción de una configuración tal como la manda el servidor en aplicaciones, ficha y unidad. */
export interface DescripcionDeConfiguracion {
  readonly marca: string;
  readonly modelo: string;
  readonly anio: number;
  readonly motor: string | null;
  readonly region: string;
}
export interface TipoDeParte {
  readonly id: string;
  readonly clave: string;
  readonly nombre: string;
  readonly nivel: 'categoria' | 'grupo' | 'tipo';
  readonly padreId: string | null;
  readonly dependeDeMotor: boolean;
}
export interface ParteDeReferencia {
  readonly id: string;
  readonly numero: string;
  readonly numeroNormalizado: string;
  readonly descripcion: string | null;
  readonly tipoParteId: string;
  readonly marcaParte: string | null;
  readonly origen: Origen;
}

export interface AplicacionDeParte {
  readonly id: string;
  readonly posicion: string;
  readonly lado: string;
  readonly nota?: string | null;
  readonly fuente?: string | null;
  readonly revisada: boolean;
}
export interface SustitutoDeResultado {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly relacion: string;
}
export interface ViaDeCruce {
  readonly numero: string;
  readonly relacion: RelacionDeCruce;
}

/**
 * Un renglón de la búsqueda o de «partes por vehículo». `existencia` y `precio` solo llegan con sus permisos y
 * «Por confirmar» su forma exacta: se leen como números (la existencia disponible en la sucursal y el precio de la lista).
 */
export interface Resultado {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly marca?: string | null;
  readonly estado?: string;
  readonly tipoOpcion: TipoOpcion;
  readonly coincidencia?: CoincidenciaDeBusqueda;
  readonly via?: ViaDeCruce;
  readonly compatibilidad: Compatibilidad;
  readonly aplicacion?: AplicacionDeParte;
  readonly aplicaciones?: readonly AplicacionDeParte[];
  readonly sustituto?: SustitutoDeResultado;
  readonly existencia?: number;
  /** Solo con `inv.existencia.consultar` e INV habilitado; se omite, no va en `null`. */
  readonly disponibilidad?: Disponibilidad;
  readonly precio?: number;
}

export interface AvisoDeBusqueda {
  readonly codigo: string;
  readonly tipoParteIds?: readonly string[];
}
export interface DesambiguarMarcas {
  readonly motivo: 'variasMarcas';
  readonly marcas: readonly {
    readonly id: string;
    readonly nombre: string;
    readonly coincidencias: number;
  }[];
}
export interface SugerenciaDeBusqueda {
  readonly tipo: 'navegarPorVehiculo' | 'busquedaAmplia';
}
/** La lista de precios con la que se calcularon los precios de una respuesta (DEC-130, punto 2). */
export interface ListaDeRespuesta {
  readonly id: string;
  readonly nombre: string;
  readonly moneda: string;
  readonly impuestoIncluido: boolean;
}
export interface RespuestaDeBusqueda {
  readonly lista?: ListaDeRespuesta;
  readonly datos: readonly Resultado[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
  readonly avisos?: readonly AvisoDeBusqueda[];
  readonly desambiguar?: DesambiguarMarcas;
  readonly sugerencias?: readonly SugerenciaDeBusqueda[];
}
export interface ConsultaDeBusqueda {
  readonly pagina: number;
  readonly tamano: number;
  readonly q?: string;
  readonly configuracionId?: string | null;
  readonly tipoParteId?: string | null;
  readonly marcaId?: string | null;
  readonly listaPrecioId?: string | null;
  readonly amplia?: boolean;
}
export interface MotorOfrecido {
  readonly configuracionId: string;
  readonly motor: string | null;
}

export interface ParteDeFicha {
  readonly parteReferenciaId: string;
  readonly numero: string;
  readonly descripcion: string | null;
  readonly tipoParte: string | null;
  readonly tipoOpcion: TipoOpcion;
}
export interface AplicacionDeFicha extends AplicacionDeParte {
  readonly configuracion: DescripcionDeConfiguracion;
}
export interface AlternativaDeFicha {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly relacion: 'equivalente' | 'sustituye' | 'mismaParte';
  readonly tipoOpcion: TipoOpcion;
  readonly existencia?: number;
  readonly precio?: number;
}
export interface Disponibilidad {
  readonly estado: 'disponible' | 'agotado' | 'noManejaExistencias';
  readonly existencia?: number;
}
export interface Ficha {
  readonly concepto: {
    readonly id: string;
    readonly codigo: string;
    readonly nombre: string;
    readonly estado: string;
    readonly marca?: string | null;
  };
  readonly partes: readonly ParteDeFicha[];
  readonly numerosAlternos: readonly { readonly numero: string }[];
  readonly aplicaciones: {
    readonly datos: readonly AplicacionDeFicha[];
    readonly pagina: number;
    readonly tamano: number;
    readonly total: number;
  };
  readonly compatibilidad?: {
    readonly estado: 'aplica' | 'verificar' | 'sinAplicacion';
    readonly aplicacion?: AplicacionDeParte;
  };
  readonly alternativas: readonly AlternativaDeFicha[];
  readonly sustitutoVigente?: {
    readonly conceptoId: string;
    readonly codigo?: string;
    readonly nombre?: string;
  };
  readonly disponibilidad?: Disponibilidad;
  readonly precio?: number;
  readonly accion: 'vender' | 'cotizar';
  readonly lista?: ListaDeRespuesta;
}
export interface ConsultaDeFicha {
  readonly configuracionId?: string | null;
  readonly listaPrecioId?: string | null;
  readonly aplicacionesPagina?: number;
  readonly aplicacionesTamano?: number;
}

export interface PersonaRef {
  readonly id: string;
  readonly nombre: string;
}
export interface Aplicacion {
  readonly id: string;
  readonly parteReferenciaId: string;
  readonly parte: { readonly numero: string; readonly descripcion: string | null };
  readonly configuracionId: string;
  readonly configuracion: DescripcionDeConfiguracion;
  readonly posicion: string;
  readonly lado: string;
  readonly nota: string | null;
  readonly fuente: string | null;
  readonly estado: 'vigente' | 'retirada';
  readonly revisada: boolean;
  readonly revisadaPor: PersonaRef | null;
  readonly revisadaEn: string | null;
  readonly versionCatalogoId: string | null;
  readonly origen: Origen;
  readonly version: number;
  readonly creadoEn: string;
}
export interface ConsultaDeAplicaciones {
  readonly pagina: number;
  readonly tamano: number;
  readonly parteReferenciaId?: string | null;
  readonly configuracionId?: string | null;
  readonly conceptoId?: string | null;
  readonly revisada?: boolean | null;
  readonly estado?: string | null;
  readonly versionId?: string | null;
  readonly origen?: string | null;
}
export interface DatosDeAplicacionNueva {
  readonly parteReferenciaId: string;
  readonly configuracionId: string;
  readonly posicion: string;
  readonly lado: string;
  readonly nota?: string;
  readonly fuente: string;
}
export interface CambioDeAplicacion {
  readonly posicion?: string;
  readonly lado?: string;
  readonly nota?: string | null;
  readonly fuente?: string | null;
  readonly estado?: 'vigente' | 'retirada';
  readonly version: number;
}

export type TipoDeCruce = 'equivalente' | 'sustitucion';
export interface ReferenciaCruzada {
  readonly id: string;
  readonly numeroOrigen: string;
  readonly numeroOrigenNormalizado: string;
  readonly numeroDestino: string;
  readonly numeroDestinoNormalizado: string;
  readonly tipo: TipoDeCruce;
  readonly direccion: 'bidireccional' | 'origenADestino';
  readonly nota: string | null;
  readonly fuente: string | null;
  readonly estado: 'vigente' | 'retirada';
  readonly versionCatalogoId: string | null;
  readonly origen: Origen;
  readonly version: number;
}
export interface DatosDeCruceNuevo {
  readonly numeroOrigen: string;
  readonly numeroDestino: string;
  readonly tipo: TipoDeCruce;
  readonly nota?: string;
  readonly fuente: string;
}
export interface CambioDeCruce {
  readonly nota?: string | null;
  readonly fuente?: string | null;
  readonly estado?: 'vigente' | 'retirada';
  readonly version: number;
}

export interface Vinculo {
  readonly id: string;
  readonly conceptoId: string;
  readonly parteReferenciaId: string;
  /** Siempre vienen en la misma consulta (DEC-130, punto 5). */
  readonly concepto: { readonly codigo: string; readonly nombre: string };
  readonly parte: { readonly numero: string; readonly descripcion: string | null };
  readonly tipoOpcion: TipoOpcion;
  readonly activo: boolean;
  readonly version: number;
}
export interface DatosDeVinculoNuevo {
  readonly conceptoId: string;
  readonly parteReferenciaId: string;
  readonly tipoOpcion: TipoOpcion;
}
export interface CambioDeVinculo {
  readonly tipoOpcion?: TipoOpcion;
  readonly activo?: boolean;
  readonly version: number;
}
export interface NumeroAlterno {
  readonly id: string;
  readonly conceptoId: string;
  readonly numero: string;
  readonly numeroNormalizado: string;
  readonly activo: boolean;
  readonly version: number;
}
export interface CambioDeNumeroAlterno {
  readonly numero?: string;
  readonly activo?: boolean;
  readonly version: number;
}

export type EstadoDeVersion =
  'cargando' | 'incompleta' | 'conErrores' | 'validada' | 'activa' | 'reemplazada' | 'descartada';
export interface ErrorDeFilaDePaquete {
  readonly seccion: string;
  readonly fila: number;
  readonly columna?: string | null;
  readonly codigo: string;
  readonly mensaje: string;
}
export interface ResumenDeSeccion {
  readonly creados: number;
  readonly actualizados: number;
  readonly sinCambio: number;
  readonly retirados: number;
}
export interface VersionDeCatalogo {
  readonly id: string;
  readonly numero: number;
  readonly estado: EstadoDeVersion;
  readonly nombreArchivo: string;
  readonly hash: string;
  readonly totalFilas: number;
  readonly filasProcesadas: number;
  /** De 0 a 100, en una carga en segundo plano (DEC-130, punto 7). */
  readonly avance?: number;
  readonly filasConError: number;
  readonly resumen: Readonly<Record<string, ResumenDeSeccion>>;
  readonly errores: readonly ErrorDeFilaDePaquete[];
  /** Cuántos errores tuvo el paquete (la lista trae una página). */
  readonly totalErrores?: number;
  /** Solo en una versión descartada. */
  readonly motivoDescarte?: string | null;
  readonly creadoPor: PersonaRef;
  readonly creadoEn: string;
  readonly validadaEn: string | null;
  readonly activadaEn: string | null;
  readonly origen: Origen;
  readonly version: number;
}

export interface VehiculoDeUnidad {
  readonly unidadId: string;
  readonly configuracionId: string | null;
  readonly configuracion: DescripcionDeConfiguracion | null;
  readonly numeroSerie: string | null;
  readonly placa: string | null;
  readonly version: number;
  readonly advertencias?: readonly { readonly codigo: string }[];
}
export interface DatosDeVehiculoDeUnidad {
  readonly configuracionId?: string | null;
  readonly numeroSerie?: string | null;
  readonly placa?: string | null;
  readonly version?: number;
}
