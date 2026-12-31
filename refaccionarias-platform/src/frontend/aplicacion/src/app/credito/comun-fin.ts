import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '@nucleo/administracion/administracion.tipos';
import { formatearImporte } from '@nucleo/comun/importe';
import { ResultadoApi, conClave, llamarApi, parametros } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { MENSAJES_FIN } from '@nucleo/finanzas';
import type { EstadoDeDocumento, OrigenDeCartera, TipoDeMovimiento } from '@nucleo/finanzas';

/** Utilidades de las pantallas de crédito (IT-038). Los importes se muestran como los dice el servidor: no se recalculan. */

/** La moneda de la empresa cuando el servidor no manda la del documento (la sesión no la trae todavía). */
export const MONEDA_DE_LA_EMPRESA = 'MXN';

export const importeFin = (n: number | null | undefined, moneda = MONEDA_DE_LA_EMPRESA): string =>
  n === null || n === undefined ? '' : formatearImporte(n, moneda);

export const ETIQUETA_DE_DOCUMENTO: Readonly<Record<EstadoDeDocumento, string>> = {
  abierto: 'Abierto',
  saldado: 'Saldado',
  cancelado: 'Cancelado',
};

export const ETIQUETA_DE_MOVIMIENTO: Readonly<Record<TipoDeMovimiento, string>> = {
  cargo: 'Venta a crédito',
  abono: 'Abono',
  devolucion: 'Devolución',
  cancelacion: 'Cancelación',
  reversa: 'Reversa de abono',
  saldoFavor: 'Saldo a favor',
};

/** Los días vencidos en palabras: no se inventa nada si el servidor no manda el dato. */
export const diasVencidos = (n: number | null | undefined): string =>
  !n || n <= 0 ? '' : n === 1 ? '1 día' : `${n} días`;

export const MENSAJE_SIN_CREDITO =
  'Este cliente no tiene crédito asignado. Sin un límite asignado por una persona no hay crédito: no se inventa ninguno.';

export const TIPO_DE_MOTIVO_REVERSA = 'reversaAbono';
export const MENSAJE_SIN_MOTIVOS =
  'Todavía no hay motivos de reversa configurados. Pida al administrador que los dé de alta en Administración, Catálogos, Motivos.';

// ---- saldos iniciales de cartera (IT-225; SPEC-FIN-001 §14) ----
// Las cargas y su servicio viven aquí (IT-225); la marca de origen de la cartera es de `@nucleo/finanzas` (IT-263).

export const MARCA_DE_SALDO_INICIAL = 'Saldo inicial';
/** Tipo de motivo del catálogo `motivos` (§14.3). Sin semilla: los motivos los da el negocio (P-SI-7). */
export const TIPO_DE_MOTIVO_REVERSA_SALDO = 'reversaSaldoInicial';
export const MENSAJE_SOLO_CSV =
  'Solo se acepta un archivo .csv. En Excel: Archivo, Guardar como, «CSV UTF-8 (delimitado por comas)».';

/** «Saldo inicial · REF» si la partida viene del sistema anterior; vacío en lo demás. */
export function marcaDeSaldoInicial(x: OrigenDeCartera, referencia?: string | null): string {
  if (x.origen !== 'saldoInicial') return '';
  const r = x.referenciaAnterior ?? referencia;
  return r ? `${MARCA_DE_SALDO_INICIAL} · ${r}` : MARCA_DE_SALDO_INICIAL;
}

export type EstadoDeCarga = 'simulada' | 'aplicada' | 'fallida' | 'revertida';

export const ETIQUETA_DE_CARGA: Readonly<Record<EstadoDeCarga, string>> = {
  simulada: 'Simulada',
  aplicada: 'Aplicada',
  fallida: 'Fallida',
  revertida: 'Revertida',
};

/** Las advertencias de R16, en palabras. Una que no esté aquí se muestra como la mande el servidor. */
export const ETIQUETA_DE_ADVERTENCIA: Readonly<Record<string, string>> = {
  sin_linea: 'Sin línea de crédito',
  excede_limite: 'Excede su límite',
  vencido: 'Con saldo vencido',
  cliente_inactivo: 'Cliente inactivo o bloqueado',
  cliente_con_movimientos: 'Ya tiene movimientos en este sistema',
};

export interface ErrorDeFila {
  readonly fila: number;
  readonly columna?: string | null;
  readonly codigo: string;
  readonly mensaje: string;
}

export interface ResumenDeCliente {
  readonly terceroId: string;
  readonly nombre: string;
  readonly clave: string;
  readonly partidasCargo: number;
  readonly porCobrar: number;
  readonly vencido: number;
  readonly aFavor: number;
  readonly limite?: number | null;
  readonly excedido: boolean;
  readonly advertencias: readonly string[];
}

export interface PartidaDeSaldoInicial {
  readonly id: string;
  readonly fila: number;
  readonly terceroId: string;
  readonly tipo: 'cargo' | 'favor';
  readonly referencia: string;
  readonly importe: number;
  readonly saldoActual: number;
  readonly revertida: boolean;
  /** La versión propia de la partida (§14.3): es la que viaja en su reversa. */
  readonly version: number;
}

/** Lo que hay que revertir antes (`pendientes` del 422 `con_aplicaciones`; R9 y §14.6). */
export interface PendienteDeReversa {
  readonly partidaId: string;
  readonly origen: { readonly tipo: string; readonly id: string };
  readonly folio: string;
  readonly importe: number;
}

/** Cómo se dice qué se aplicó; un origen que no esté aquí se muestra como lo mande el servidor. */
export const ETIQUETA_DE_PENDIENTE: Readonly<Record<string, string>> = {
  'fin.abono': 'Abono',
  'ven.devolucion': 'Devolución',
  'ven.documento': 'Venta',
};

/** El `origen.tipo` de un saldo a favor que viene de un saldo inicial (§14.3, §14.4). */
export const ORIGEN_SALDO_INICIAL = 'fin.saldo_inicial';

/** El objeto carga de §14.4. La lista no trae `resumenPorCliente`, `partidas`, `errores` ni `advertencias`. */
export interface CargaDeSaldos {
  readonly id: string;
  readonly estado: EstadoDeCarga;
  readonly nombreArchivo: string;
  readonly fechaCorte: string;
  readonly huella?: string | null;
  readonly totalFilas: number;
  readonly filasCorrectas: number;
  readonly filasConError: number;
  readonly filasConAdvertencia: number;
  readonly partidasCargo: number;
  readonly importePorCobrar: number;
  readonly partidasFavor: number;
  readonly importeAFavor: number;
  readonly clientes: number;
  readonly resumenPorCliente?: readonly ResumenDeCliente[];
  readonly partidas?: readonly PartidaDeSaldoInicial[];
  readonly errores?: readonly ErrorDeFila[];
  readonly advertencias?: readonly ErrorDeFila[];
  readonly creadoPor: { readonly id: string; readonly nombre: string };
  readonly creadoEn: string;
  readonly reversa?: { readonly revertidaEn: string } | null;
  readonly acciones?: readonly string[] | null;
  readonly version: number;
}

export interface EnvioDeSaldos {
  readonly archivo: File;
  readonly fechaCorte: string;
  /** Solo al aplicar: la huella de la simulación y los totales de control que escribió la persona (R10, R11). */
  readonly aplicar?: {
    readonly huella: string;
    readonly totalPorCobrar: string;
    readonly totalAFavor: string;
    readonly partidasCargo?: string;
    readonly partidasFavor?: string;
  };
}

export interface ReversaDeSaldoPeticion {
  readonly operacionId: string;
  readonly motivoId: string;
  readonly version: number;
}

export const MENSAJES_SALDO_INICIAL: Readonly<Record<string, string>> = {
  ...MENSAJES_FIN,
  'fin.saldo_inicial.transicion_invalida':
    'Eso ya no se puede revertir: la carga no está aplicada o la partida ya estaba revertida.',
  'fin.saldo_inicial.operacion_repetida': 'Esa reversa ya estaba registrada.',
  'fin.saldo_inicial.archivo_no_valido':
    'El archivo no es válido: revise el formato, los encabezados y las columnas.',
  'fin.saldo_inicial.archivo_demasiado_grande':
    'El archivo es demasiado grande: hasta 5,000 filas y 5 MB. Divídalo en varios.',
  'fin.saldo_inicial.simulacion_requerida': 'Antes de aplicar hay que simular este archivo.',
  'fin.saldo_inicial.simulacion_obsoleta':
    'La simulación ya no sirve para este archivo y esta fecha de corte. Simule otra vez.',
  'fin.saldo_inicial.totales_requeridos': 'Escriba los totales de control del sistema anterior.',
  'fin.saldo_inicial.totales_no_cuadran':
    'Los totales de control no coinciden con la suma del archivo. No se escribió nada.',
  'fin.saldo_inicial.con_errores':
    'El archivo tiene filas con error. No se escribió ninguna partida.',
  'fin.saldo_inicial.con_aplicaciones':
    'Ya se aplicó algo sobre estos saldos. Primero revierta esos abonos o aplicaciones.',
  'fin.saldo_inicial.fecha_corte_no_valida': 'La fecha de corte no puede ser posterior a hoy.',
};

/** Cliente de las rutas de §14.4. No hay `PUT`, `PATCH` ni `DELETE`: se corrige con una reversa (R9). */
@Injectable({ providedIn: 'root' })
export class SaldosInicialesServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/fin/saldos-iniciales`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_SALDO_INICIAL);
  }

  plantilla(): Promise<ResultadoApi<Blob>> {
    return this.llamar(this.http.get(`${this.base}/plantilla`, { responseType: 'blob' }));
  }

  /** Sin `aplicar` simula; con él aplica. `simular` viaja siempre: no tiene valor por omisión. */
  cargar(d: EnvioDeSaldos, clave: string): Promise<ResultadoApi<CargaDeSaldos>> {
    const f = new FormData();
    f.set('archivo', d.archivo);
    f.set('simular', d.aplicar ? 'false' : 'true');
    f.set('fechaCorte', d.fechaCorte);
    const a = d.aplicar;
    if (a) {
      f.set('huella', a.huella);
      f.set('totalPorCobrarEsperado', a.totalPorCobrar);
      f.set('totalAFavorEsperado', a.totalAFavor);
      if (a.partidasCargo) f.set('partidasCargoEsperadas', a.partidasCargo);
      if (a.partidasFavor) f.set('partidasFavorEsperadas', a.partidasFavor);
    }
    return this.llamar(this.http.post<CargaDeSaldos>(this.base, f, conClave(clave)));
  }

  listar(c: {
    pagina: number;
    tamano: number;
    estado?: string | null;
    desde?: string | null;
    hasta?: string | null;
  }): Promise<ResultadoApi<Pagina<CargaDeSaldos>>> {
    const params = parametros(c, { estado: c.estado, desde: c.desde, hasta: c.hasta });
    return this.llamar(this.http.get<Pagina<CargaDeSaldos>>(this.base, { params }));
  }

  obtener(id: string, pagina: number, tamano: number): Promise<ResultadoApi<CargaDeSaldos>> {
    const params = parametros({ pagina, tamano });
    return this.llamar(
      this.http.get<CargaDeSaldos>(`${this.base}/${encodeURIComponent(id)}`, { params }),
    );
  }

  /** El 428 de la reversa lo atiende el interceptor y reenvía con la misma clave. */
  revertir(
    destino: { readonly cargaId: string } | { readonly partidaId: string },
    d: ReversaDeSaldoPeticion,
    clave: string,
  ): Promise<ResultadoApi<CargaDeSaldos>> {
    const ruta =
      'partidaId' in destino
        ? `partidas/${encodeURIComponent(destino.partidaId)}`
        : encodeURIComponent(destino.cargaId);
    return this.llamar(
      this.http.post<CargaDeSaldos>(`${this.base}/${ruta}/revertir`, d, conClave(clave)),
    );
  }
}

// ---- por pagar (IT-405; SPEC-FIN-002 §5.2, contrato de F1 de IT-394) ----

export type EstadoDePorPagar = 'abierto' | 'saldado' | 'cancelado';

export const ETIQUETA_DE_POR_PAGAR: Readonly<Record<EstadoDePorPagar, string>> = {
  abierto: 'Abierto',
  saldado: 'Saldado',
  cancelado: 'Cancelado',
};

export interface AplicacionPorPagar {
  readonly id: string;
  readonly tipo: string;
  readonly origenTipo: string;
  readonly origenId: string;
  readonly importe: number;
  readonly creadoEn: string;
  readonly compensaAId?: string | null;
}

/** El documento por pagar tal como lo manda el servidor. Saldo, vencido y días vencidos no se recalculan aquí. */
export interface DocumentoPorPagar {
  readonly id: string;
  readonly proveedorId: string;
  readonly proveedor: { readonly id: string; readonly nombre: string };
  readonly origen: { readonly tipo: string; readonly id: string };
  readonly folioProveedor: string;
  readonly fechaDocumento: string;
  readonly vence: string;
  readonly fechaProgramada?: string | null;
  readonly importe: number;
  readonly saldo: number;
  readonly vencido: boolean;
  readonly diasVencido: number;
  readonly estado: EstadoDePorPagar;
  readonly moneda: string;
  readonly sucursalId: string;
  readonly version: number;
  /** Solo en el detalle. */
  readonly aplicaciones?: readonly AplicacionPorPagar[];
}

export interface ConsultaDePorPagar {
  readonly pagina: number;
  readonly tamano: number;
  readonly proveedorId?: string | null;
  readonly estado?: EstadoDePorPagar | null;
  readonly vencidos?: boolean | null;
  readonly venceHasta?: string | null;
  readonly programadoHasta?: string | null;
}

export const ETIQUETA_DE_APLICACION: Readonly<Record<string, string>> = {
  pago: 'Pago',
  saldoFavor: 'Saldo a favor',
  cancelacion: 'Cancelación',
  reversa: 'Reversa',
  saldoInicial: 'Saldo inicial',
};

export const MENSAJES_POR_PAGAR: Readonly<Record<string, string>> = {
  ...MENSAJES_FIN,
  'fin.por_pagar.no_abierto': 'Solo un documento abierto se programa.',
  'fin.por_pagar.con_aplicaciones': 'Tiene aplicaciones vigentes: primero hay que revertirlas.',
  'fin.por_pagar.proveedor_no_valido': 'El proveedor no existe o no está activo en esta empresa.',
  'core.no_existe': 'El documento ya no existe en esta empresa.',
  'core.permiso.denegado': 'No tiene permiso para esta acción.',
  'core.version_obsoleta':
    'Otra persona cambió este documento mientras usted trabajaba. Se debe volver a leer; revise y confirme de nuevo.',
};

/** Cliente de las rutas de por pagar de F1. No existe ruta que cree el documento ni escriba saldo (BR-FIN-004). */
@Injectable({ providedIn: 'root' })
export class PorPagarServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/fin/por-pagar`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_POR_PAGAR);
  }

  listar(c: ConsultaDePorPagar): Promise<ResultadoApi<Pagina<DocumentoPorPagar>>> {
    const params = parametros(c, {
      proveedorId: c.proveedorId,
      estado: c.estado,
      vencidos: c.vencidos,
      venceHasta: c.venceHasta,
      programadoHasta: c.programadoHasta,
    });
    return this.llamar(this.http.get<Pagina<DocumentoPorPagar>>(this.base, { params }));
  }

  obtener(id: string): Promise<ResultadoApi<DocumentoPorPagar>> {
    return this.llamar(this.http.get<DocumentoPorPagar>(`${this.base}/${encodeURIComponent(id)}`));
  }

  /** `fechaProgramada: null` quita la programación. Solo viajan esos dos campos: nada derivado. */
  programar(
    id: string,
    d: { readonly fechaProgramada: string | null; readonly version: number },
    clave: string,
  ): Promise<ResultadoApi<DocumentoPorPagar>> {
    return this.llamar(
      this.http.put<DocumentoPorPagar>(
        `${this.base}/${encodeURIComponent(id)}/programacion`,
        d,
        conClave(clave),
      ),
    );
  }
}

// ---- pagos a proveedores (IT-405; SPEC-FIN-002 §5.2, contrato de F2 de IT-401) ----

/** Tipos del catálogo `motivos`. Sin semilla: los da el negocio («pendiente de dato»). */
export const TIPO_DE_FORMA_DE_PAGO_PROVEEDOR = 'formaPagoProveedor';
export const TIPO_DE_MOTIVO_REVERSA_PAGO = 'reversaPagoProveedor';
export const MENSAJE_SIN_FORMAS_DE_PAGO =
  'Todavía no hay formas de pago a proveedor configuradas. Pida al administrador que las dé de alta en Administración, Catálogos, Motivos (tipo «Forma de pago a proveedor»).';
export const MENSAJE_SIN_MOTIVOS_DE_PAGO =
  'Todavía no hay motivos de reversa de pago a proveedor configurados. Pida al administrador que los dé de alta en Administración, Catálogos, Motivos (tipo «Reversa de pago a proveedor»).';

export type EstadoDePago = 'vigente' | 'revertido';
export const ETIQUETA_DE_PAGO: Readonly<Record<EstadoDePago, string>> = {
  vigente: 'Vigente',
  revertido: 'Revertido',
};

export interface AplicacionDePago {
  readonly documentoPorPagarId: string;
  readonly folioProveedor: string;
  readonly importe: number;
  readonly saldoDespues: number;
}

export interface PagoProveedor {
  readonly id: string;
  readonly folio: string;
  readonly proveedorId: string;
  readonly proveedor: { readonly id: string; readonly nombre: string };
  readonly fechaPago: string;
  readonly formaPago: { readonly id: string; readonly descripcion: string };
  readonly referencia?: string | null;
  readonly importe: number;
  readonly estado: EstadoDePago;
  readonly observaciones?: string | null;
  readonly sucursalId: string;
  readonly version: number;
  readonly creadoEn: string;
  readonly revertidoEn?: string | null;
  readonly motivoDeReversaId?: string | null;
  readonly aplicaciones: readonly AplicacionDePago[];
  readonly saldoProveedor: number;
}

export interface ConsultaDePagos {
  readonly pagina: number;
  readonly tamano: number;
  readonly proveedorId?: string | null;
  readonly desde?: string | null;
  readonly hasta?: string | null;
  readonly folio?: string | null;
}

/** Cuerpo de `POST /fin/pagos-proveedor`. Ninguna cifra derivada (saldo) viaja. Con `aplicaciones` el pago es explícito. */
export interface PeticionDePagoProveedor {
  readonly pagoId: string;
  readonly proveedorId: string;
  readonly fechaPago?: string;
  readonly formaPagoId: string;
  readonly referencia?: string;
  readonly importe: number;
  readonly aplicaciones?: readonly { documentoPorPagarId: string; importe: number }[];
  readonly observaciones?: string;
}

export interface PeticionDeReversaDePago {
  readonly operacionId: string;
  readonly motivoId: string;
  readonly version: number;
}

export const MENSAJES_PAGO_PROVEEDOR: Readonly<Record<string, string>> = {
  ...MENSAJES_POR_PAGAR,
  'fin.pago_proveedor.ya_registrado': 'Ese pago ya estaba registrado.',
  'fin.pago_proveedor.ya_revertido': 'Ese pago ya estaba revertido.',
  'fin.pago_proveedor.proveedor_no_valido':
    'El proveedor no existe o no está activo en esta empresa.',
  'fin.pago_proveedor.sin_adeudo': 'El proveedor no tiene documentos abiertos en esta sucursal.',
  'fin.pago_proveedor.excede_adeudo':
    'El pago es mayor que lo que se debe al proveedor. No hay excedente ni anticipo: baje el importe.',
  'fin.pago_proveedor.excede_saldo':
    'Un documento ya no debe tanto como se quiere aplicar. Vuelva a leer los saldos y capture de nuevo.',
  'fin.pago_proveedor.documento_no_es_del_proveedor':
    'Uno de los documentos no es de este proveedor o no es de esta sucursal.',
  'fin.pago_proveedor.forma_no_valida': 'La forma de pago no existe o no está activa.',
};

/** Cliente de las rutas de pagos de F2. Un pago no se edita ni se borra: se revierte, completo. No mueve caja ni banco. */
@Injectable({ providedIn: 'root' })
export class PagosProveedorServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/fin/pagos-proveedor`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_PAGO_PROVEEDOR);
  }

  listar(c: ConsultaDePagos): Promise<ResultadoApi<Pagina<PagoProveedor>>> {
    const params = parametros(c, {
      proveedorId: c.proveedorId,
      desde: c.desde,
      hasta: c.hasta,
      folio: c.folio,
    });
    return this.llamar(this.http.get<Pagina<PagoProveedor>>(this.base, { params }));
  }

  obtener(id: string): Promise<ResultadoApi<PagoProveedor>> {
    return this.llamar(this.http.get<PagoProveedor>(`${this.base}/${encodeURIComponent(id)}`));
  }

  registrar(d: PeticionDePagoProveedor, clave: string): Promise<ResultadoApi<PagoProveedor>> {
    return this.llamar(this.http.post<PagoProveedor>(this.base, d, conClave(clave)));
  }

  /** El 428 (autorización de otra persona) lo atiende el interceptor y reenvía con la misma clave. */
  revertir(
    id: string,
    d: PeticionDeReversaDePago,
    clave: string,
  ): Promise<ResultadoApi<PagoProveedor>> {
    return this.llamar(
      this.http.post<PagoProveedor>(
        `${this.base}/${encodeURIComponent(id)}/revertir`,
        d,
        conClave(clave),
      ),
    );
  }
}
