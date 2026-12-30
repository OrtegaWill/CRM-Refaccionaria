import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '@nucleo/administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '@nucleo/comun/llamar-api';
import { MENSAJES_COM } from '@nucleo/compras';
import { ENTORNO } from '@nucleo/configuracion/entorno';

/** Estados de la orden (SPEC-COM-002 §5.3). */
export type EstadoDeOrden = 'borrador' | 'autorizada' | 'enviada' | 'cancelada' | 'cerrada';
/** Se deriva de la compra de la orden; nulo mientras no se envía. */
export type EstadoDeRecepcionDeOrden = 'sinRecibir' | 'parcial' | 'recibida';

export interface LineaDeOrden {
  readonly id: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly unidad?: { readonly clave?: string; readonly nombre?: string };
  readonly cantidad: number;
  readonly recibida: number;
  readonly pendiente: number;
  readonly requisicionLineaId: string | null;
  readonly cotizacionLineaId: string | null;
  /** Solo con `cat.costo.consultar`; sin él el servidor los omite. */
  readonly costoUnitario?: number;
  readonly importe?: number;
}

export interface Orden {
  readonly id: string;
  readonly folio: string;
  readonly estado: EstadoDeOrden;
  readonly estadoRecepcion: EstadoDeRecepcionDeOrden | null;
  readonly proveedor: { readonly id: string; readonly nombre: string };
  readonly cotizacionId: string | null;
  readonly almacenId: string | null;
  readonly fechaEntregaEsperada: string | null;
  readonly observaciones: string | null;
  readonly moneda: string;
  readonly lineas: readonly LineaDeOrden[];
  readonly autorizacion: {
    readonly id: string | null;
    readonly autorizadoPor: { readonly id: string; readonly nombre: string };
    readonly fecha: string;
  } | null;
  readonly compraId: string | null;
  readonly compraFolio: string | null;
  readonly motivo: string | null;
  readonly version: number;
  readonly creadoPor: { readonly id: string; readonly nombre: string };
  readonly creadoEn: string;
  /** Solo con `cat.costo.consultar`. */
  readonly importeTotal?: number;
}

export interface LineaDeOrdenNueva {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly costoUnitario: number;
  readonly requisicionLineaId?: string;
  readonly cotizacionLineaId?: string;
}

export interface DatosDeOrdenNueva {
  readonly ordenId: string;
  readonly proveedorId: string;
  readonly cotizacionId?: string;
  readonly almacenId?: string;
  readonly fechaEntregaEsperada?: string;
  readonly observaciones?: string;
  readonly lineas: readonly LineaDeOrdenNueva[];
}

export interface AccionDeOrden {
  readonly motivoId: string;
  readonly version: number;
}

export interface ConsultaDeOrdenes {
  readonly pagina: number;
  readonly tamano: number;
  readonly estado?: string | null;
  readonly folio?: string | null;
}

/** Textos de los errores de la orden (SPEC-COM-002 §5.3; `ErroresDeCompras`). */
export const MENSAJES_ORDEN: Readonly<Record<string, string>> = {
  'com.orden.sin_lineas': 'Agregue al menos un producto a la orden.',
  'com.orden.ya_registrada': 'Ya existe una orden con ese identificador y otro contenido.',
  'com.orden.estado_no_valido':
    'La orden ya cambió de estado y no admite esa operación. Se volvió a leer.',
  'com.orden.con_recepciones': 'La orden ya tiene mercancía recibida: no se puede cancelar.',
  'com.orden.linea_no_valida':
    'Una línea no corresponde a la requisición o a la cotización de origen.',
  'core.autorizacion.no_valida':
    'La autorización ya no vale (venció, se usó o la orden cambió). Vuelva a confirmar para pedir otra.',
  'core.version_obsoleta':
    'Otra persona cambió esta orden mientras usted trabajaba. Se volvió a leer; revise y confirme de nuevo.',
};

const seg = encodeURIComponent;

/** Cliente de las órdenes de compra (IT-409; SPEC-COM-002 §5.3). Toda escritura lleva `Idempotency-Key`. */
@Injectable({ providedIn: 'root' })
export class OrdenesServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/com/ordenes`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, { ...MENSAJES_COM, ...MENSAJES_ORDEN });
  }

  listar(c: ConsultaDeOrdenes): Promise<ResultadoApi<Pagina<Orden>>> {
    return this.llamar(
      this.http.get<Pagina<Orden>>(this.base, {
        params: parametros(c, { estado: c.estado, folio: c.folio }),
      }),
    );
  }

  obtener(id: string): Promise<ResultadoApi<Orden>> {
    return this.llamar(this.http.get<Orden>(`${this.base}/${seg(id)}`));
  }

  registrar(d: DatosDeOrdenNueva, clave: string): Promise<ResultadoApi<Orden>> {
    return this.llamar(this.http.post<Orden>(this.base, d, conClave(clave)));
  }

  /** El 428 lo atiende el interceptor: reenvía con `autorizacionId` y la misma clave. */
  confirmar(id: string, version: number, clave: string): Promise<ResultadoApi<Orden>> {
    return this.llamar(
      this.http.post<Orden>(`${this.base}/${seg(id)}/confirmar`, { version }, conClave(clave)),
    );
  }

  enviar(id: string, version: number, clave: string): Promise<ResultadoApi<Orden>> {
    return this.llamar(
      this.http.post<Orden>(`${this.base}/${seg(id)}/enviar`, { version }, conClave(clave)),
    );
  }

  cancelar(id: string, d: AccionDeOrden, clave: string): Promise<ResultadoApi<Orden>> {
    return this.llamar(
      this.http.post<Orden>(`${this.base}/${seg(id)}/cancelar`, d, conClave(clave)),
    );
  }

  cerrar(id: string, d: AccionDeOrden, clave: string): Promise<ResultadoApi<Orden>> {
    return this.llamar(this.http.post<Orden>(`${this.base}/${seg(id)}/cerrar`, d, conClave(clave)));
  }
}
