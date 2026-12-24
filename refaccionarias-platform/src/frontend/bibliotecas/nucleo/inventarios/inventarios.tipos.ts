/**
 * Contrato de INV en la interfaz (IT-030). Copia de SPEC-INV-001 §5.1 y SPEC-INV-002 §5.1, con DEC-122 y DEC-127
 * y la precisión de costo de SC-013. Los enumerados viajan en camelCase y las cantidades son decimales positivos:
 * el signo lo da `sentido`. `costoUnitario`, `costoPromedio`, `valor` y todo importe **se omiten** sin
 * `cat.costo.consultar`: no vienen en `null`, y por eso aquí son opcionales. Los costos llevan 4 decimales.
 */

/** Las personas viajan siempre como `{ id, nombre }` (DEC-129, punto 3). */
export interface Persona {
  readonly id: string;
  readonly nombre: string;
}

// ---- almacenes y ubicaciones ----

export type TipoDeAlmacen = 'vendible' | 'noVendible';

export interface Almacen {
  readonly id: string;
  readonly clave: string;
  readonly nombre: string;
  readonly tipo: TipoDeAlmacen;
  readonly activo: boolean;
  readonly version: number;
}

export interface DatosDeAlmacen {
  readonly clave: string;
  readonly nombre: string;
  readonly tipo: TipoDeAlmacen;
}

/** La `clave` no se edita; un almacén no se borra, se desactiva con `activo: false`. */
export interface CambioDeAlmacen {
  readonly nombre?: string;
  readonly tipo?: TipoDeAlmacen;
  readonly activo?: boolean;
  readonly version: number;
}

export type NivelDeUbicacion = 'zona' | 'pasillo' | 'anaquel' | 'nivel' | 'posicion';

export const NIVELES_DE_UBICACION: readonly NivelDeUbicacion[] = [
  'zona',
  'pasillo',
  'anaquel',
  'nivel',
  'posicion',
];

export interface Ubicacion {
  readonly id: string;
  readonly almacenId: string;
  readonly padreId: string | null;
  readonly nivel: NivelDeUbicacion;
  readonly clave: string;
  readonly nombre: string;
  readonly activo: boolean;
  readonly version: number;
}

export interface DatosDeUbicacion {
  readonly almacenId: string;
  readonly padreId?: string;
  readonly nivel: NivelDeUbicacion;
  readonly clave: string;
  readonly nombre: string;
}

export interface CambioDeUbicacion {
  readonly nombre?: string;
  readonly activo?: boolean;
  readonly version: number;
}

// ---- saldos, kardex y movimientos ----

export interface Saldo {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly almacenId: string;
  readonly existencia: number;
  readonly reservado: number;
  readonly disponible: number;
  readonly enTransito: number;
  readonly costoPromedio?: number;
  readonly ultimoMovimientoId: string | null;
}

export interface ConsultaDeSaldos {
  readonly pagina: number;
  readonly tamano: number;
  readonly conceptoId?: string | null;
  readonly almacenId?: string | null;
  readonly q?: string;
  readonly soloConExistencia?: boolean;
}

export interface OrigenDeMovimiento {
  readonly tipo: string;
  readonly id: string;
  readonly lineaId: string | null;
}

export interface Movimiento {
  readonly id: string;
  readonly creadoEn: string;
  readonly tipo: string;
  /** +1 entrada, −1 salida. */
  readonly sentido: 1 | -1;
  readonly cantidad: number;
  readonly costoUnitario?: number;
  readonly existenciaResultante: number;
  readonly origen: OrigenDeMovimiento;
  readonly compensaAId: string | null;
  readonly compensadoPorId: string | null;
  readonly usuario: Persona;
  readonly autorizacionId: string | null;
}

export interface ConsultaDeMovimientos {
  readonly pagina: number;
  readonly tamano: number;
  /** Obligatorios en el kardex. */
  readonly conceptoId: string;
  readonly almacenId: string;
  readonly desde?: string;
  readonly hasta?: string;
  readonly tipo?: string;
  readonly orden?: '-creadoEn';
}

/** Movimiento manual (`inv.movimiento.registrar`). `autorizacionId` lo agrega el interceptor del 428. */
export interface DatosDeMovimientoManual {
  readonly tipo: string;
  readonly conceptoId: string;
  readonly almacenId: string;
  readonly cantidad: number;
  readonly costoUnitario?: number;
  readonly motivoId: string;
  readonly observaciones?: string;
}

// ---- apertura ----

export interface ErrorDeFilaDeApertura {
  readonly fila: number;
  readonly columna: string | null;
  readonly codigo: string;
  readonly mensaje: string;
}

export interface Apertura {
  readonly id: string;
  readonly estado: 'simulada' | 'aplicada';
  readonly almacenId: string;
  readonly totalFilas: number;
  readonly filasCorrectas: number;
  readonly filasConError: number;
  readonly movimientosCreados: number;
  readonly errores: readonly ErrorDeFilaDeApertura[];
  readonly creadoPor: Persona;
  readonly creadoEn: string;
  /** La da la simulación; aplicar la devuelve y es obligatoria (DEC-129, punto 5). */
  readonly huella?: string;
}

// ---- reservas y negativos ----

export type EstadoDeReserva = 'activa' | 'consumida' | 'liberada';

export interface Reserva {
  readonly id: string;
  readonly conceptoId: string;
  /** Viajan en la misma consulta (DEC-129, punto 2). */
  readonly codigo: string;
  readonly nombre: string;
  readonly almacenId: string;
  readonly cantidad: number;
  readonly cantidadConsumida: number;
  readonly pendiente: number;
  readonly vigenteHasta: string | null;
  readonly estado: EstadoDeReserva;
  readonly origen: OrigenDeMovimiento;
  readonly liberadaMotivo: string | null;
  readonly creadaPor: Persona;
  readonly creadaEn: string;
  readonly version: number;
}

export interface ConsultaDeReservas {
  readonly pagina: number;
  readonly tamano: number;
  readonly conceptoId?: string | null;
  readonly almacenId?: string | null;
  readonly estado?: EstadoDeReserva | 'todos' | null;
  readonly origenTipo?: string;
  readonly origenId?: string;
  readonly vencidas?: boolean;
}

export type EstadoDeNegativo = 'pendiente' | 'regularizado';

export interface Negativo {
  readonly id: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly almacenId: string;
  readonly cantidad: number;
  readonly cantidadRegularizada: number;
  readonly movimientoId: string;
  readonly autorizacionId: string | null;
  readonly estado: EstadoDeNegativo;
  readonly creadoEn: string;
  readonly regularizadoEn: string | null;
}

export interface ConsultaDeNegativos {
  readonly pagina: number;
  readonly tamano: number;
  readonly estado?: EstadoDeNegativo | 'todos' | null;
  readonly conceptoId?: string | null;
  readonly almacenId?: string | null;
}

// ---- valuación ----

export interface RenglonDeValuacion {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly almacenId: string;
  readonly existencia: number;
  readonly costoPromedio: number;
  readonly valor: number;
  readonly negativa?: boolean;
}

export interface Valuacion {
  readonly datos: readonly RenglonDeValuacion[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
  readonly fecha: string;
  readonly moneda: string;
  readonly valorTotal: number;
}

export interface ConsultaDeValuacion {
  readonly pagina: number;
  readonly tamano: number;
  /** Obligatoria y no futura. */
  readonly fecha: string;
  readonly almacenId?: string | null;
  readonly conceptoId?: string | null;
  readonly categoriaId?: string | null;
}

// ---- conteos ----

export type TipoDeConteo = 'completo' | 'ciclico';
export type EstadoDeConteo = 'abierto' | 'cerrado' | 'autorizado' | 'cancelado';

export interface LineaDeConteo {
  readonly id: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly ubicacionId: string | null;
  /** `null` o ausente mientras no se captura. Nunca se muestra como cero. */
  readonly cantidadContada?: number | null;
  readonly noContado?: boolean;
  /** Se omiten mientras el conteo está `abierto` (conteo a ciegas, FR-INV-009). */
  readonly existenciaFoto?: number;
  readonly movimientosDurante?: number;
  readonly diferencia?: number;
  readonly contadoPor?: readonly string[];
}

export interface Conteo {
  readonly id: string;
  readonly folio: string;
  readonly almacenId: string;
  readonly tipo: TipoDeConteo;
  readonly alcance: {
    readonly ubicacionId: string | null;
    readonly conceptoIds: readonly string[] | null;
  };
  readonly estado: EstadoDeConteo;
  readonly abiertoPor: Persona;
  readonly abiertoEn: string;
  readonly cerradoPor: Persona | null;
  readonly cerradoEn: string | null;
  readonly autorizadoPor: Persona | null;
  readonly autorizadoEn: string | null;
  readonly ajusteId: string | null;
  readonly lineas?: readonly LineaDeConteo[];
  /** Las líneas se paginan (DEC-129, punto 4). */
  readonly pagina: number;
  readonly tamano: number;
  readonly totalLineas: number;
  /** Solo en la respuesta de autorizar. */
  readonly ajuste?: { readonly id: string; readonly folio: string };
  readonly version: number;
}

export interface ConsultaDeConteos {
  readonly pagina: number;
  readonly tamano: number;
  readonly almacenId?: string | null;
  readonly estado?: EstadoDeConteo | null;
  readonly desde?: string;
  readonly hasta?: string;
}

export interface DatosDeConteoNuevo {
  readonly almacenId: string;
  readonly tipo: TipoDeConteo;
  readonly ubicacionId?: string;
  readonly conceptoIds?: readonly string[];
}

export interface CapturaDeConteo {
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly ubicacionId?: string;
}

export interface AutorizacionDeConteo {
  readonly lineaIds?: readonly string[];
  readonly motivo?: string;
  readonly version: number;
}

// ---- ajustes ----

export type ClaseDeAjuste = 'ajuste' | 'merma';
export type EstadoDeAjuste = 'solicitado' | 'autorizado' | 'rechazado';

export interface LineaDeAjuste {
  readonly id: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly sentido: 1 | -1;
  readonly cantidad: number;
  readonly costoUnitario?: number;
  readonly movimientoId: string | null;
}

export interface Ajuste {
  readonly id: string;
  readonly folio: string;
  readonly clase: ClaseDeAjuste;
  readonly almacenId: string;
  readonly motivoId: string;
  readonly observaciones: string | null;
  readonly estado: EstadoDeAjuste;
  readonly conteoId: string | null;
  readonly traspasoId: string | null;
  readonly solicitadoPor: Persona;
  readonly solicitadoEn: string;
  readonly autorizadoPor: Persona | null;
  readonly autorizadoEn: string | null;
  readonly autoautorizada: boolean;
  readonly lineas: readonly LineaDeAjuste[];
  readonly version: number;
}

export interface ConsultaDeAjustes {
  readonly pagina: number;
  readonly tamano: number;
  readonly estado?: EstadoDeAjuste | null;
  readonly clase?: ClaseDeAjuste | null;
  readonly almacenId?: string | null;
  readonly conceptoId?: string | null;
  readonly desde?: string;
  readonly hasta?: string;
}

export interface LineaDeAjusteNueva {
  readonly conceptoId: string;
  readonly sentido: 1 | -1;
  readonly cantidad: number;
  /** Solo entradas y solo con `cat.costo.consultar`. */
  readonly costoUnitario?: number;
}

export interface DatosDeAjusteNuevo {
  /** UUID v7 de la terminal: pasa a ser el id del documento (IT-167). */
  readonly ajusteId?: string;
  readonly clase: ClaseDeAjuste;
  readonly almacenId: string;
  readonly motivoId: string;
  readonly observaciones?: string;
  readonly lineas: readonly LineaDeAjusteNueva[];
}

// ---- traspasos ----

export type EstadoDeTraspaso =
  | 'solicitado'
  | 'autorizado'
  | 'rechazado'
  | 'enviado'
  | 'recibidoParcial'
  | 'recibido'
  | 'cerrado';

export interface LineaDeTraspaso {
  readonly id: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly cantidadSolicitada: number;
  readonly cantidadEnviada: number;
  readonly cantidadRecibida: number;
  readonly cantidadDanada: number;
  readonly diferencia: number;
}

export interface Traspaso {
  readonly id: string;
  readonly folio: string;
  readonly almacenOrigenId: string;
  /** Nulo en un traspaso a otra sucursal (IT-456): ahí el destino es `sucursalDestinoId`. */
  readonly almacenDestinoId: string | null;
  /** Solo en un traspaso a otra sucursal (IT-456). */
  readonly sucursalDestinoId?: string | null;
  /** La solicitud recibida de la que nació (IT-456). */
  readonly solicitudId?: string | null;
  readonly estado: EstadoDeTraspaso;
  readonly motivo: string | null;
  readonly solicitadoPor: Persona;
  readonly autorizadoPor: Persona | null;
  readonly enviadoPor: Persona | null;
  readonly enviadoEn: string | null;
  readonly cerradoEn: string | null;
  readonly ajusteId: string | null;
  readonly lineas: readonly LineaDeTraspaso[];
  readonly version: number;
}

export interface ConsultaDeTraspasos {
  readonly pagina: number;
  readonly tamano: number;
  readonly estado?: EstadoDeTraspaso | null;
  readonly almacenOrigenId?: string | null;
  readonly almacenDestinoId?: string | null;
  readonly desde?: string;
  readonly hasta?: string;
  /** «almacen»: solo entre almacenes de la sucursal; «sucursal»: solo a otra sucursal (IT-456). Sin él, todos. */
  readonly destino?: 'almacen' | 'sucursal';
}

export interface DatosDeTraspasoNuevo {
  /** UUID v7 de la terminal: pasa a ser el id del documento (IT-167). */
  readonly traspasoId?: string;
  readonly almacenOrigenId: string;
  /** Entre almacenes de la sucursal. Excluyente con `sucursalDestinoId` y `solicitudId` (IT-456). */
  readonly almacenDestinoId?: string;
  /** A otra sucursal (IT-456). */
  readonly sucursalDestinoId?: string;
  /** Desde una solicitud recibida (IT-456): sin `lineas`. */
  readonly solicitudId?: string;
  readonly motivo?: string;
  readonly lineas?: readonly { readonly conceptoId: string; readonly cantidad: number }[];
}

export interface EnvioDeTraspaso {
  readonly lineas?: readonly { readonly lineaId: string; readonly cantidad: number }[];
  readonly version: number;
}

export interface RecepcionDeTraspaso {
  readonly lineas: readonly {
    readonly lineaId: string;
    readonly cantidadRecibida: number;
    readonly cantidadDanada?: number;
  }[];
  readonly version: number;
}

// ---- solicitudes entre sucursales (IT-455, IT-463) ----

/** Una sucursal de la empresa distinta de la propia: solo id y nombre (`GET /inv/sucursales-red`, pendiente de IT-463). */
export interface SucursalDeRed {
  readonly id: string;
  readonly nombre: string;
}

export type EstadoDeSolicitudRed = 'solicitada' | 'atendida' | 'cancelada' | 'rechazada';
export type DireccionDeSolicitudRed = 'enviadas' | 'recibidas';

export interface LineaDeSolicitudRed {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly cantidad: number;
}

export interface SolicitudRed {
  readonly id: string;
  readonly folio: string;
  readonly direccion: DireccionDeSolicitudRed;
  readonly sucursalOrigenId: string;
  readonly sucursalDestinoId: string;
  readonly almacenDestinoId: string | null;
  readonly estado: EstadoDeSolicitudRed;
  readonly motivo: string | null;
  readonly rechazoMotivo: string | null;
  readonly cancelacionMotivo: string | null;
  readonly solicitadaEn: string;
  readonly resueltaEn: string | null;
  readonly lineas: readonly LineaDeSolicitudRed[];
  readonly version: number;
}

export interface ConsultaDeSolicitudesRed {
  readonly pagina: number;
  readonly tamano: number;
  readonly direccion?: DireccionDeSolicitudRed | null;
  readonly estado?: EstadoDeSolicitudRed | null;
  readonly desde?: string;
  readonly hasta?: string;
}

export interface DatosDeSolicitudRed {
  /** UUID v7 de la terminal: pasa a ser el id del documento (IT-167). */
  readonly solicitudId?: string;
  readonly sucursalOrigenId: string;
  readonly almacenDestinoId: string;
  readonly motivo?: string;
  readonly lineas: readonly { readonly conceptoId: string; readonly cantidad: number }[];
}

// ---- mínimos, máximos, resurtido y sin movimiento ----

export interface ProductoAlmacen {
  readonly conceptoId: string;
  readonly almacenId: string;
  /** `null` si el negocio no los ha definido: nunca se siembran. */
  readonly minimo: number | null;
  readonly maximo: number | null;
  readonly puntoReorden: number | null;
  readonly ubicacionId: string | null;
  readonly version?: number;
  readonly codigo: string;
  readonly nombre: string;
}

export interface ConsultaDeProductosAlmacen {
  readonly pagina: number;
  readonly tamano: number;
  readonly conceptoId?: string | null;
  readonly almacenId?: string | null;
  readonly q?: string;
}

/** `PUT`: crea sin `version`, actualiza con ella. Un valor vaciado va como `null`. */
export interface CambioDeProductoAlmacen {
  readonly conceptoId: string;
  readonly almacenId: string;
  readonly minimo?: number | null;
  readonly maximo?: number | null;
  readonly puntoReorden?: number | null;
  readonly ubicacionId?: string | null;
  readonly version?: number;
}

export interface SugerenciaDeResurtido {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly almacenId: string;
  readonly existencia: number;
  readonly disponible: number;
  readonly enTransito: number;
  readonly minimo: number | null;
  readonly maximo: number | null;
  readonly puntoReorden: number;
  readonly cantidadSugerida: number | null;
  readonly sinMaximo?: boolean;
}

export interface ConsultaDeResurtido {
  readonly pagina: number;
  readonly tamano: number;
  readonly almacenId?: string | null;
  readonly categoriaId?: string | null;
}

export interface RenglonSinMovimiento {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly almacenId: string;
  readonly existencia: number;
  readonly ultimoMovimientoEn: string | null;
  readonly diasSinMovimiento: number;
  readonly costoPromedio?: number;
  readonly valor?: number;
}

export interface ConsultaSinMovimiento {
  readonly pagina: number;
  readonly tamano: number;
  /** Obligatorio y mayor que cero: lo decide el negocio, la interfaz no propone un valor. */
  readonly dias: number;
  readonly almacenId?: string | null;
  readonly categoriaId?: string | null;
}

// ---- verificación y recálculo de saldos (SPEC-INV-001 §5.1, enmienda H-40; IT-377) ----

export interface VerificacionDeSaldos {
  readonly id: string;
  readonly iniciadaEn: string;
  readonly terminadaEn: string;
  readonly saldosRevisados: number;
  /** El total real; `datos` trae como máximo 100. */
  readonly diferencias: number;
}

/** Lo guardado en el saldo y lo que suma su origen. */
export interface CifrasDeVerificacion {
  readonly existencia: number;
  readonly sumaDeMovimientos: number;
  readonly reservado: number;
  readonly sumaDeReservas: number;
  readonly enTransito: number;
  readonly sumaDeTransito: number;
}

export interface DiferenciaDeSaldo {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly almacenId: string;
  readonly almacenNombre: string;
  readonly detectado: CifrasDeVerificacion;
  readonly vigente: CifrasDeVerificacion;
  readonly persiste: boolean;
}

export interface VerificacionConsultada {
  /** `null`: la sucursal nunca se ha verificado. */
  readonly verificacion: VerificacionDeSaldos | null;
  readonly datos: readonly DiferenciaDeSaldo[];
}

export interface LineaARecalcular {
  readonly conceptoId: string;
  readonly almacenId: string;
}

export interface CifrasDeSaldo {
  readonly existencia: number;
  readonly reservado: number;
  readonly enTransito: number;
}

export interface LineaRecalculada {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly almacenId: string;
  readonly recalculado: boolean;
  readonly antes: CifrasDeSaldo;
  readonly despues: CifrasDeSaldo;
  readonly disponibleNegativo: boolean;
}

export interface Recalculo {
  readonly lineas: readonly LineaRecalculada[];
}

// ---- recepción y existencia en red (IT-465, SPEC-INV-003 §5.1 y §5.3) ----

export type EstadoDeEntrante = 'enviado' | 'recibidoParcial' | 'recibido' | 'cerrado';

/** `enTransito` es derivado (enviado - recibido - dañado; 0 al cerrar). `costoEnvio` solo con `cat.costo.consultar`. */
export interface LineaDeTraspasoEntrante {
  readonly id: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly cantidadEnviada: number;
  readonly cantidadRecibida: number;
  readonly cantidadDanada: number;
  readonly enTransito: number;
  readonly costoEnvio?: number | null;
}

/** Lo que otra sucursal envió y esta ya conoce (`GET /inv/traspasos-entrantes`). */
export interface TraspasoEntrante {
  readonly id: string;
  readonly folio: string;
  readonly sucursalOrigenId: string;
  readonly solicitudId: string | null;
  readonly almacenDestinoId: string | null;
  readonly estado: EstadoDeEntrante;
  readonly motivo: string | null;
  readonly enviadoEn: string;
  readonly recibidoEn: string;
  readonly lineas: readonly LineaDeTraspasoEntrante[];
  readonly version: number;
}

export interface ConsultaDeTraspasosEntrantes {
  readonly pagina: number;
  readonly tamano: number;
  readonly estado?: EstadoDeEntrante | null;
}

/** Cuerpo de `POST /inv/traspasos-entrantes/{id}/recibir`: cada cantidad es de esta entrega, no acumulada. */
export interface RecepcionDeEntrante {
  readonly recepcionId: string;
  /** Solo la primera vez, si el entrante no trae almacén de destino. */
  readonly almacenId?: string;
  readonly lineas: readonly {
    readonly lineaId: string;
    readonly cantidadRecibida: number;
    readonly cantidadDanada?: number;
  }[];
  readonly version: number;
}

export interface SucursalConExistencia {
  readonly sucursalId: string;
  readonly nombre: string;
  readonly hayExistencia: boolean;
  /** Solo con `inv.existencia.consultar_red_cantidad`: sin ese permiso el servidor no lo manda. */
  readonly disponible?: number;
  readonly fechaCorte: string;
  readonly antiguedadMin: number;
  readonly estadoDato: 'vigente' | 'atrasado';
}

export interface ExistenciaRed {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly disponibleEnRed: boolean;
  readonly sucursales: readonly SucursalConExistencia[];
}
