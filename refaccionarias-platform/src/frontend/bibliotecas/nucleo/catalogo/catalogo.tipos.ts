/**
 * Contratos de CAT-001 tal como los fija SPEC-CAT-001 §5.1 (IT-024). Los importes son decimales con dos
 * decimales (BR-CAT-006), la moneda va aparte; los enumerados en camelCase; las fechas en ISO 8601 con zona.
 */

export type TipoDeConcepto = 'producto' | 'servicio' | 'concepto';
export type EstadoDeConcepto = 'activo' | 'descontinuado' | 'sustituido' | 'inactivo';
export type TipoDeCodigo = 'barras' | 'secundario';
export type CoincidenciaDeConcepto =
  'codigoInterno' | 'codigoBarras' | 'codigoSecundario' | 'texto' | (string & {});

export interface CodigoDeConcepto {
  readonly id: string;
  readonly codigo: string;
  readonly tipo: TipoDeCodigo;
}

export interface Concepto {
  readonly id: string;
  readonly tipo: TipoDeConcepto;
  readonly codigo: string;
  readonly nombre: string;
  readonly descripcion: string | null;
  readonly categoriaId: string | null;
  readonly marcaId: string | null;
  readonly unidadMedidaId: string;
  readonly manejaExistencias: boolean;
  /** Se omite sin `cat.costo.consultar`: no viene en `null`. */
  readonly costoReferencia?: number | null;
  readonly estado: EstadoDeConcepto;
  readonly sustitutoId: string | null;
  readonly sustituto?: { readonly id: string; readonly codigo: string; readonly nombre: string };
  /** Marca del alta urgente (SPEC-CAT-003 §4). Ausente o `null`: concepto normal. */
  readonly revisionEstado?: 'por_revisar' | 'adoptado' | 'unido' | null;
  readonly codigos: readonly CodigoDeConcepto[];
  /** La duración se expresa en minutos (DEC-116, decisión 8). */
  readonly servicio?: {
    readonly precioMinimo: number | null;
    readonly duracionEstimada: number | null;
  };
  readonly impuestoIds: readonly string[];
  readonly coincidencia?: CoincidenciaDeConcepto;
  readonly version: number;
  readonly creadoEn: string;
}

export interface ConsultaDeConceptos {
  readonly pagina: number;
  readonly tamano: number;
  readonly q?: string;
  readonly tipo?: TipoDeConcepto | null;
  /** Filtro: un estado de concepto o `todos` (IT-870); sin estado, los no inactivos. */
  readonly estado?: EstadoDeConcepto | 'todos' | null;
  readonly categoriaId?: string | null;
  readonly marcaId?: string | null;
  readonly codigo?: string;
}

export interface DatosDeConceptoNuevo {
  readonly tipo: TipoDeConcepto;
  readonly codigo: string;
  readonly nombre: string;
  readonly descripcion?: string;
  readonly categoriaId?: string;
  readonly marcaId?: string;
  readonly unidadMedidaId: string;
  readonly manejaExistencias?: boolean;
  readonly costoReferencia?: number;
  readonly codigos?: readonly { readonly codigo: string; readonly tipo: TipoDeCodigo }[];
  readonly servicio?: { readonly precioMinimo?: number; readonly duracionEstimada?: number };
  readonly impuestoIds?: readonly string[];
}

/**
 * Cuerpo de `POST /cat/conceptos/alta-urgente` (SPEC-CAT-003 §5): solo productos, así que no lleva `tipo`. El costo solo
 * viaja si lo escribió quien tiene `cat.costo.consultar`.
 */
export interface DatosDeAltaUrgente {
  readonly codigo: string;
  readonly nombre: string;
  readonly unidadMedidaId: string;
  readonly categoriaId: string;
  readonly marcaId?: string;
  readonly impuestoIds: readonly string[];
  readonly codigos?: readonly { readonly codigo: string; readonly tipo: TipoDeCodigo }[];
  /** Sin `listaPrecioId` el servidor usa la lista de omisión de mostrador (DEC-268). */
  readonly precio: { readonly listaPrecioId?: string; readonly importe: number };
  readonly costoReferencia?: number;
  readonly nota: string;
}

/** «Lo mismo que `POST /cat/conceptos` más el precio creado» (SPEC-CAT-003 §5). */
export type RespuestaDeAltaUrgente = Concepto & { readonly precio?: Precio };

/** `tipo` y `codigo` son inmutables (DEC-115, punto 4). */
export interface CambioDeConcepto {
  readonly nombre?: string;
  readonly descripcion?: string | null;
  readonly categoriaId?: string | null;
  readonly marcaId?: string | null;
  readonly unidadMedidaId?: string;
  readonly manejaExistencias?: boolean;
  readonly costoReferencia?: number | null;
  readonly estado?: 'activo' | 'descontinuado' | 'sustituido';
  readonly sustitutoId?: string | null;
  readonly codigos?: readonly { readonly codigo: string; readonly tipo: TipoDeCodigo }[];
  readonly servicio?: {
    readonly precioMinimo?: number | null;
    readonly duracionEstimada?: number | null;
  };
  /** Reemplaza el conjunto completo. */
  readonly impuestoIds?: readonly string[];
  readonly version: number;
}

export interface RenglonDeHistorialDeConcepto {
  readonly id: string;
  readonly creadoEn: string;
  readonly usuario: { readonly id: string; readonly nombre: string };
  readonly tipo: 'concepto' | 'costo' | 'precio';
  readonly campo: string;
  readonly valorAnterior: string | null;
  readonly valorNuevo: string | null;
  readonly listaPrecioId: string | null;
  readonly motivo: string | null;
}

// ---- clasificaciones ----

export type NombreDeClasificacion = 'categorias' | 'marcas' | 'unidades';

export interface Conversion {
  readonly haciaUnidadId: string;
  readonly factor: number;
}

/** Una categoría, una marca o una unidad de medida: lo que no aplica a la clasificación se omite. */
export interface Clasificacion {
  readonly id: string;
  readonly clave: string;
  readonly nombre: string;
  readonly padreId?: string | null;
  readonly activo: boolean;
  readonly conversiones?: readonly Conversion[];
  readonly version: number;
}

export interface DatosDeClasificacion {
  readonly clave: string;
  readonly nombre: string;
  readonly padreId?: string | null;
  readonly conversiones?: readonly Conversion[];
}

export interface CambioDeClasificacion {
  readonly clave?: string;
  readonly nombre?: string;
  readonly padreId?: string | null;
  readonly activo?: boolean;
  readonly conversiones?: readonly Conversion[];
  readonly version: number;
}

// ---- listas y precios ----

export interface ListaDePrecios {
  readonly id: string;
  readonly clave: string;
  readonly nombre: string;
  readonly descripcion: string | null;
  readonly monedaId: string;
  /** Si el precio de la lista incluye impuesto (DEC-116 CAT, decisión 1). */
  readonly impuestoIncluido?: boolean;
  readonly activa: boolean;
  readonly version: number;
}

export interface DatosDeLista {
  readonly clave: string;
  readonly nombre: string;
  readonly descripcion?: string;
  readonly monedaId: string;
  readonly impuestoIncluido?: boolean;
}

export interface CambioDeLista {
  readonly nombre?: string;
  readonly descripcion?: string | null;
  readonly monedaId?: string;
  readonly impuestoIncluido?: boolean;
  readonly activa?: boolean;
  readonly version: number;
}

export interface Precio {
  readonly id: string;
  readonly conceptoId: string;
  /** Código y nombre del producto (IT-028): la tabla no pide el concepto aparte. */
  readonly concepto: { readonly codigo: string; readonly nombre: string };
  readonly listaPrecioId: string;
  readonly importe: number;
  readonly impuestoIncluido: boolean;
  readonly vigenteDesde: string;
  readonly vigenteHasta: string | null;
  readonly motivo: string | null;
  readonly creadoPor: { readonly id: string; readonly nombre: string };
  readonly creadoEn: string;
  /** Un precio programado cancelado (DEC-116, decisión 4). */
  readonly cancelado?: boolean;
}

export interface ConsultaDePrecios {
  readonly pagina: number;
  readonly tamano: number;
  readonly conceptoId?: string | null;
  readonly listaPrecioId?: string | null;
  readonly vigenteEn?: string;
}

export interface DatosDePrecio {
  readonly conceptoId: string;
  readonly listaPrecioId: string;
  readonly importe: number;
  readonly vigenteDesde?: string;
  readonly motivo?: string;
}

export interface AdvertenciaDePrecio {
  readonly codigo: string;
  readonly mensaje: string;
}

export interface RespuestaDePrecio {
  readonly precio: Precio;
  readonly anterior: {
    readonly id: string;
    readonly importe: number;
    readonly vigenteHasta: string;
  } | null;
  readonly advertencias: readonly AdvertenciaDePrecio[];
}

export type TipoDeAjuste = 'porcentaje' | 'importe';
/** Redondeo configurable del cambio masivo (DEC-116 CAT, decisión 6): a .00 o a .50. */
export type RedondeoMasivo = '0.00' | '0.50';

export interface CambioMasivo {
  readonly listaPrecioId: string;
  readonly alcance: {
    readonly categoriaId?: string;
    readonly marcaId?: string;
    readonly conceptoIds?: readonly string[];
    readonly tipo?: TipoDeConcepto;
  };
  readonly ajuste: {
    readonly tipo: TipoDeAjuste;
    readonly valor: number;
    readonly redondeo?: RedondeoMasivo;
  };
  readonly vigenteDesde?: string;
  readonly motivo: string;
  /** Simulación previa obligatoria: sin aplicar nada (DEC-116 CAT, decisión 6). */
  readonly simular: boolean;
  /** Huella de la simulación: la da el servidor al simular y aplicar la devuelve (sin ella, 422 `simulacion_requerida`). */
  readonly huella?: string;
}

export interface RespuestaDeCambioMasivo {
  readonly cambiados: number;
  readonly omitidos: readonly {
    readonly conceptoId: string;
    readonly codigo: string;
    readonly motivo: string;
  }[];
  readonly advertencias: readonly {
    readonly conceptoId: string;
    readonly codigo: string;
    readonly mensaje: string;
  }[];
  readonly vigenteDesde: string;
  /** Huella de la simulación, que aplicar debe devolver. */
  readonly huella?: string;
  /** Renglones de la simulación, si el servidor los entrega. */
  readonly previsualizacion?: readonly {
    readonly conceptoId: string;
    readonly codigo: string;
    readonly importeActual: number;
    readonly importeNuevo: number;
  }[];
}

// ---- importación ----

export interface ErrorDeFila {
  readonly fila: number;
  readonly columna: string | null;
  readonly codigo: string;
  readonly mensaje: string;
}

export interface Importacion {
  readonly id: string;
  /** `procesando`: más de 5,000 filas, el servidor responde 202 y se consulta su avance. */
  readonly estado: 'simulada' | 'aplicada' | 'procesando' | 'fallida';
  /** Huella de la simulación, que aplicar debe devolver. */
  readonly huella?: string;
  /** Avance de una importación en segundo plano, de 0 a 100. */
  readonly avance?: number;
  readonly nombreArchivo: string;
  readonly simular: boolean;
  readonly totalFilas: number;
  readonly filasCorrectas: number;
  readonly filasConError: number;
  readonly conceptosCreados: number;
  readonly conceptosActualizados: number;
  readonly preciosCreados: number;
  /** DEC-296 pto 4 (IT-752): filas cuyo conjunto de impuestos se escribe. Opcional: servidor anterior. */
  readonly impuestosAsignados?: number;
  /** DEC-296 pto 4: conceptos nuevos que reciben el impuesto por omisión. Opcional. */
  readonly impuestosPorOmision?: number;
  /** DEC-296 pto 4: conceptos nuevos que quedan sin impuestos. Opcional. */
  readonly conceptosNuevosSinImpuesto?: number;
  readonly errores: readonly ErrorDeFila[];
  readonly creadoPor: { readonly id: string; readonly nombre: string };
  readonly creadoEn: string;
  readonly aplicadaEn: string | null;
}

// ---- impuestos, margen mínimo y equivalencias (IT-029, C6) ----

/** Un impuesto del catálogo; `tasa` es un porcentaje de 0 a 100. */
export interface Impuesto {
  readonly id: string;
  readonly clave: string;
  readonly nombre: string;
  readonly tasa: number;
  readonly activo: boolean;
  readonly version: number;
}

export interface DatosDeImpuesto {
  readonly clave: string;
  readonly nombre: string;
  readonly tasa: number;
}

export interface CambioDeImpuesto {
  readonly nombre?: string;
  readonly tasa?: number;
  readonly activo?: boolean;
  readonly version: number;
}

/** Margen mínimo de un concepto o de una categoría (solo uno de los dos), con `cat.costo.consultar`. */
export interface MargenMinimo {
  readonly id: string;
  readonly conceptoId: string | null;
  readonly categoriaId: string | null;
  /** De 0 a menos de 100, con cuatro decimales como máximo: se mide sobre el precio. */
  readonly porcentaje: number;
  readonly version: number;
}

/** `version` solo al cambiar un margen que ya existe. */
export interface DatosDeMargen {
  readonly conceptoId?: string;
  readonly categoriaId?: string;
  readonly porcentaje: number;
  readonly version?: number;
}

export type DireccionDeEquivalencia = 'bidireccional' | 'direccional';

export interface Equivalencia {
  readonly id: string;
  readonly conceptoId: string;
  readonly equivalenteId: string;
  readonly equivalenteCodigo: string;
  readonly equivalenteNombre: string;
  readonly direccion: DireccionDeEquivalencia;
  readonly nota: string | null;
  readonly activa: boolean;
  /** `true`: la declaró el otro producto (bidireccional) y se cambia desde él; `equivalente*` es ese producto. */
  readonly inversa: boolean;
  readonly version: number;
}

export interface DatosDeEquivalencia {
  readonly equivalenteId: string;
  readonly direccion: DireccionDeEquivalencia;
  readonly nota?: string;
}

export interface CambioDeEquivalencia {
  readonly direccion?: DireccionDeEquivalencia;
  readonly nota?: string;
  readonly activa?: boolean;
  readonly version: number;
}

// ---- precios de sucursal y su política (IT-600; SPEC-CAT-002 §5) ----

/** Política de precio de sucursal de una lista y, si trae `categoriaId`, de una categoría. Es dato de la empresa. */
export interface PoliticaDePrecioSucursal {
  readonly id: string;
  readonly listaPrecioId: string;
  readonly categoriaId: string | null;
  /** Variación mínima y máxima sobre el precio de la empresa, en porcentaje (puede ser negativa). */
  readonly variacionMinPct: number;
  readonly variacionMaxPct: number;
  readonly activa: boolean;
  readonly vigenteDesde: string;
  readonly version: number;
}

/**
 * Cuerpo del `PUT /cat/politicas-precio-sucursal`: crea o cambia la de (lista, categoría). Al cambiar, `version` es
 * obligatoria y solo viaja lo que cambió (un campo que no viene no cambia).
 */
export interface DatosDePoliticaDePrecioSucursal {
  readonly listaPrecioId: string;
  readonly categoriaId?: string;
  readonly variacionMinPct?: number;
  readonly variacionMaxPct?: number;
  readonly activa?: boolean;
  readonly vigenteDesde?: string;
  readonly version?: number;
}

/** Precio de la sucursal de la sesión; nunca se edita: se cierra su vigencia o se cancela si está programado. */
export interface PrecioDeSucursal {
  readonly id: string;
  readonly sucursalId: string;
  readonly conceptoId: string;
  readonly listaPrecioId: string;
  readonly importe: number;
  readonly impuestoIncluido: boolean;
  readonly vigenteDesde: string;
  readonly vigenteHasta: string | null;
  /** `activo` o `cancelado`. */
  readonly estado: string;
  readonly motivo: string;
  readonly creadoPor: { readonly id: string; readonly nombre: string };
  readonly creadoEn: string;
  readonly cancelado: boolean;
  readonly concepto: { readonly codigo: string; readonly nombre: string };
}

/** Exige `conceptoId` o `listaPrecioId` (o los dos). */
export interface ConsultaDePreciosDeSucursal {
  readonly pagina: number;
  readonly tamano: number;
  readonly conceptoId?: string | null;
  readonly listaPrecioId?: string | null;
  readonly vigenteEn?: string;
}

/** Cuerpo del alta. Sin `sucursalId`: sale de la sesión (regla dura 4). `autorizacionId` lo agrega el interceptor tras el 428. */
export interface DatosDePrecioDeSucursal {
  readonly conceptoId: string;
  readonly listaPrecioId: string;
  readonly importe: number;
  readonly vigenteDesde?: string;
  readonly motivo: string;
}

export interface RangoDePrecio {
  readonly minimo: number;
  readonly maximo: number;
}

/** Como la respuesta de `POST /cat/precios`, más el precio de la empresa y el rango con que se juzgó. */
export interface RespuestaDePrecioDeSucursal {
  readonly precio: PrecioDeSucursal;
  readonly anterior: {
    readonly id: string;
    readonly importe: number;
    readonly vigenteHasta: string | null;
  } | null;
  readonly advertencias: readonly AdvertenciaDePrecio[];
  readonly precioEmpresa: number;
  readonly rango: RangoDePrecio;
}

/** Por qué un precio de sucursal no se aplicaría (SPEC-CAT-002 §6, DV2-12; IT-607). */
export type MotivoFueraDePolitica = 'sinPolitica' | 'sinPrecioEmpresa' | 'fueraDeRango';

/**
 * Un precio de sucursal abierto o programado que, en `evaluadoEn` (hoy, o su inicio si es futuro), no se aplicaría:
 * en la venta se usa el de la empresa. No se edita ni se borra. `precioEmpresa` y `rango` son nulos cuando no hay de
 * dónde sacarlos. Sin costo. Solo trae el id de la lista.
 */
export interface PrecioFueraDePolitica {
  readonly id: string;
  readonly conceptoId: string;
  readonly listaPrecioId: string;
  readonly importe: number;
  readonly vigenteDesde: string;
  readonly vigenteHasta: string | null;
  readonly evaluadoEn: string;
  readonly precioEmpresa: number | null;
  readonly rango: RangoDePrecio | null;
  readonly motivo: MotivoFueraDePolitica;
  readonly concepto: { readonly codigo: string; readonly nombre: string };
}
