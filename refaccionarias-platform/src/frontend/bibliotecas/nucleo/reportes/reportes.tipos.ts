/**
 * Contrato de REP en la interfaz (SPEC-REP-001 §6.1, IT-057). Los tipos describen lo que el servidor manda: la pantalla no
 * calcula nada de dinero (criterio 1) y no pide empresa ni sucursal (salen de la sesión).
 */

/** `importe` 2 decimales, `costo` 4, `cantidad` 4, `porcentaje` 2; `persona` es `{ id, nombre }`. */
export type TipoDeColumna =
  | 'texto'
  | 'codigo'
  | 'fecha'
  | 'fechaHora'
  | 'importe'
  | 'costo'
  | 'cantidad'
  | 'porcentaje'
  | 'entero'
  | 'logico'
  | 'persona';

export interface ColumnaDeReporte {
  readonly clave: string;
  readonly titulo: string;
  readonly tipo: TipoDeColumna;
}

/** Cómo se pide un filtro: `fecha`, `lista` (con `opciones`), `id`, `texto`, `entero` o `logico`. */
export interface FiltroDeDefinicion {
  readonly clave: string;
  readonly titulo: string;
  readonly tipo: string;
  readonly obligatorio: boolean;
  readonly opciones?: readonly string[] | null;
  /** El servidor ofrece una lista para elegir (`GET /rep/{reporte}/opciones/{filtro}`): solo así se muestra un selector. */
  readonly conOpciones?: boolean;
}

/** Un total que no es columna: título y tipo vienen de la definición (SPEC-REP-001 §6.1, precisiones), nunca se deducen. */
export interface TotalDeDefinicion {
  readonly clave: string;
  readonly titulo: string;
  readonly tipo: TipoDeColumna;
}

/** Una opción de un filtro de persona, caja, categoría, marca o almacén. */
export interface OpcionDeFiltro {
  readonly id: string;
  readonly nombre: string;
}

export interface RespuestaDeOpciones {
  readonly datos: readonly OpcionDeFiltro[];
  readonly total?: number;
}

export type TiempoDeReporte = 'periodo' | 'momento';
export type FormatoDeExportacion = 'xlsx' | 'pdf';

/** Un reporte que `GET /rep` ofrece al usuario. */
export interface DefinicionDeReporte {
  readonly reporte: string;
  readonly titulo: string;
  readonly grupo: string;
  readonly tiempo: TiempoDeReporte;
  readonly filtros: readonly FiltroDeDefinicion[];
  readonly agrupaciones?: readonly string[] | null;
  readonly totales?: readonly TotalDeDefinicion[] | null;
  readonly formatos: readonly FormatoDeExportacion[];
  readonly admiteEmpresa: boolean;
}

export interface RespuestaDeLista {
  /** La fecha local `AAAA-MM-DD` de la sucursal de la sesión: de ella salen «hoy» y los atajos, no del reloj de la PC. */
  readonly hoy: string;
  readonly datos: readonly DefinicionDeReporte[];
}

export interface PersonaDeReporte {
  readonly id: string;
  readonly nombre: string;
}

/** Una fila: una propiedad por columna, más los identificadores para abrir el documento (que no son columnas). */
export type FilaDeReporte = Readonly<Record<string, unknown>> & {
  readonly documentoId?: string;
  readonly conceptoId?: string;
  readonly clienteId?: string;
};

export interface AvisoDeReporte {
  readonly codigo: string;
  readonly mensaje: string;
}

export interface PeriodoDeReporte {
  readonly desde: string;
  readonly hasta: string;
  readonly zona: string;
}

/** Respuesta 200 de `GET /rep/{reporte}`. Los totales vienen del servidor sobre todo el filtro: nunca se suman en pantalla. */
export interface RespuestaDeReporte {
  readonly reporte: string;
  readonly periodo?: PeriodoDeReporte | null;
  readonly alcance: 'sucursal' | 'empresa';
  readonly generadoEn: string;
  readonly moneda: string;
  readonly agrupar?: string | null;
  readonly columnas: readonly ColumnaDeReporte[];
  readonly datos: readonly FilaDeReporte[];
  readonly totales: Readonly<Record<string, unknown>>;
  readonly avisos: readonly AvisoDeReporte[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

/** Lo que se pregunta: filtros ya en texto (`desde`, `hasta`, `agrupar` y los propios del reporte), orden con `-` y página. */
export interface ConsultaDeReporte {
  readonly reporte: string;
  readonly filtros: Readonly<Record<string, string>>;
  readonly orden?: string | null;
  readonly pagina: number;
  readonly tamano: number;
}

export type EstadoDeExportacion = 'pendiente' | 'procesando' | 'lista' | 'fallida' | 'caducada';

export interface Exportacion {
  readonly id: string;
  readonly reporte: string;
  readonly titulo: string;
  readonly filtros: Readonly<Record<string, unknown>>;
  readonly formato: FormatoDeExportacion;
  readonly estado: EstadoDeExportacion;
  readonly filas?: number | null;
  readonly solicitadoEn: string;
  readonly terminadoEn?: string | null;
  readonly venceEn?: string | null;
  readonly error?: { readonly codigo: string; readonly mensaje: string } | null;
}

export interface PaginaDeExportaciones {
  readonly datos: readonly Exportacion[];
  readonly total?: number;
}

/** Resultado de pedir un archivo: o llegó (200) o se prepara en segundo plano (202). */
export type ResultadoDeExportar =
  | { readonly tipo: 'archivo'; readonly archivo: Blob; readonly nombre: string }
  | { readonly tipo: 'segundoPlano'; readonly exportacionId: string; readonly estado: string };

/** `GET /rep/taller` (IT-581, SPEC-TAL-005 §5.2). Sin `tal.importe.consultar` no viaja ningún importe ni moneda de línea. */
export interface IndicadoresDelTaller {
  readonly hoy: string;
  readonly periodo: { readonly desde: string; readonly hasta: string; readonly zona: string };
  readonly generadoEn: string;
  readonly moneda: string;
  readonly abiertas: readonly { readonly estado: string; readonly total: number }[];
  readonly terminadas: number;
  readonly pendientes: {
    readonly numero: number;
    readonly importe?: number;
    readonly elementos: readonly PendienteDeAutorizar[];
  };
  readonly cumplimiento: {
    readonly numerador: number;
    readonly denominador: number;
    readonly razon: number | null;
  };
  readonly avisos: readonly { readonly codigo: string; readonly mensaje: string }[];
}

export interface PendienteDeAutorizar {
  readonly presupuestoId: string;
  readonly ordenId: string;
  readonly folio: string;
  readonly cliente: string;
  readonly enviadoEn: string;
  readonly dias: number;
  readonly importe?: number;
  readonly moneda?: string;
}
