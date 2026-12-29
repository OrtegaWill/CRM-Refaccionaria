import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '@nucleo/administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '@nucleo/comun/llamar-api';
import { MENSAJES_COM } from '@nucleo/compras';
import { ENTORNO } from '@nucleo/configuracion/entorno';

/** Tipos y estados del documento del proveedor (SPEC-COM-002 §5.4). */
export type TipoDeDocumento = 'factura' | 'notaCredito';
export type EstadoDeDocumento = 'vigente' | 'cancelado';
export type TipoDeOrigen = 'com.recepcion' | 'com.devolucion';

export interface OrigenDeDocumento {
  readonly tipo: TipoDeOrigen;
  readonly id: string;
  /** Solo con `cat.costo.consultar`; sin él el servidor lo omite. */
  readonly importeReferencia?: number;
}

export interface DocumentoProveedor {
  readonly id: string;
  readonly tipo: TipoDeDocumento;
  readonly proveedor: { readonly id: string; readonly nombre: string };
  readonly folioProveedor: string;
  readonly fechaDocumento: string;
  readonly vence?: string;
  readonly subtotal: number;
  readonly impuestos: number;
  readonly total: number;
  /** Solo con `cat.costo.consultar`. */
  readonly importeReferencia?: number;
  readonly diferencia?: number;
  readonly moneda: string;
  readonly origenes: readonly OrigenDeDocumento[];
  readonly observaciones: string | null;
  readonly autorizacionId: string | null;
  /** Nulo con FIN deshabilitado: el documento se registró sin adeudo en el sistema. */
  readonly porPagarId: string | null;
  readonly estado: EstadoDeDocumento;
  readonly motivo: string | null;
  readonly version: number;
  readonly creadoPor: { readonly id: string; readonly nombre: string };
  readonly creadoEn: string;
}

export interface RecepcionSinDocumento {
  readonly id: string;
  readonly folio: string;
  readonly compraId: string;
  readonly compraFolio: string;
  readonly proveedor: { readonly id: string; readonly nombre: string };
  /** Solo con `cat.costo.consultar`. */
  readonly importeRecibido?: number;
  readonly creadoEn: string;
}

export interface DatosDeDocumentoNuevo {
  readonly documentoId: string;
  readonly tipo: TipoDeDocumento;
  readonly proveedorId: string;
  readonly folioProveedor: string;
  readonly fechaDocumento: string;
  readonly vence?: string;
  readonly subtotal: number;
  readonly impuestos: number;
  readonly origenes: readonly { readonly tipo: TipoDeOrigen; readonly id: string }[];
  readonly observaciones?: string;
}

export interface CancelacionDeDocumento {
  readonly motivoId: string;
  readonly version: number;
}

export interface ConsultaDeDocumentos {
  readonly pagina: number;
  readonly tamano: number;
  readonly proveedorId?: string | null;
  readonly tipo?: string | null;
  readonly estado?: string | null;
  readonly desde?: string | null;
  readonly hasta?: string | null;
}

/** Textos de los errores del documento del proveedor (SPEC-COM-002 §5.4; `ErroresDeCompras`). */
export const MENSAJES_DOCUMENTO: Readonly<Record<string, string>> = {
  'com.documento_proveedor.repetido':
    'Ya hay un documento vigente de este proveedor con ese tipo y ese folio.',
  'com.documento_proveedor.origen_no_valido':
    'Una recepción o devolución no corresponde: debe ser del mismo proveedor, de esta sucursal y del tipo que pide el documento.',
  'com.documento_proveedor.origen_ya_documentado':
    'Una recepción o devolución ya tiene un documento vigente. Ábralo o cancélelo antes de capturar otro.',
  'com.documento_proveedor.con_pagos':
    'El documento ya tiene pagos o aplicaciones en cuentas por pagar: no se puede cancelar.',
  'com.documento_proveedor.fin_no_disponible':
    'El documento tiene adeudo y finanzas no está disponible: no se puede cancelar ahora.',
  'com.documento_proveedor.estado_no_valido':
    'El documento ya cambió de estado y no admite esa operación. Se volvió a leer.',
  'com.documento_proveedor.ya_registrada':
    'Ya existe un documento con ese identificador y otro contenido.',
  'core.autorizacion.no_valida':
    'La autorización ya no vale (venció, se usó o el documento cambió). Vuelva a registrar para pedir otra.',
  'core.version_obsoleta':
    'Otra persona cambió este documento mientras usted trabajaba. Se volvió a leer; revise y confirme de nuevo.',
};

const seg = encodeURIComponent;

/** Cliente del documento del proveedor (IT-470; SPEC-COM-002 §5.4). Toda escritura lleva `Idempotency-Key`. */
@Injectable({ providedIn: 'root' })
export class DocumentosProveedorServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/com`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, { ...MENSAJES_COM, ...MENSAJES_DOCUMENTO });
  }

  listar(c: ConsultaDeDocumentos): Promise<ResultadoApi<Pagina<DocumentoProveedor>>> {
    return this.llamar(
      this.http.get<Pagina<DocumentoProveedor>>(`${this.base}/documentos-proveedor`, {
        params: parametros(c, {
          proveedorId: c.proveedorId,
          tipo: c.tipo,
          estado: c.estado,
          desde: c.desde,
          hasta: c.hasta,
        }),
      }),
    );
  }

  obtener(id: string): Promise<ResultadoApi<DocumentoProveedor>> {
    return this.llamar(
      this.http.get<DocumentoProveedor>(`${this.base}/documentos-proveedor/${seg(id)}`),
    );
  }

  /** El 428 de la diferencia lo atiende el interceptor: reenvía con `autorizacionId` y la misma clave. */
  registrar(d: DatosDeDocumentoNuevo, clave: string): Promise<ResultadoApi<DocumentoProveedor>> {
    return this.llamar(
      this.http.post<DocumentoProveedor>(`${this.base}/documentos-proveedor`, d, conClave(clave)),
    );
  }

  cancelar(
    id: string,
    d: CancelacionDeDocumento,
    clave: string,
  ): Promise<ResultadoApi<DocumentoProveedor>> {
    return this.llamar(
      this.http.post<DocumentoProveedor>(
        `${this.base}/documentos-proveedor/${seg(id)}/cancelar`,
        d,
        conClave(clave),
      ),
    );
  }

  /** Solo existe con `sinDocumento=true`; sin él el servidor responde 400. */
  recepcionesSinDocumento(
    proveedorId: string,
    pagina = 1,
    tamano = 50,
  ): Promise<ResultadoApi<Pagina<RecepcionSinDocumento>>> {
    return this.llamar(
      this.http.get<Pagina<RecepcionSinDocumento>>(`${this.base}/recepciones`, {
        params: parametros({ pagina, tamano }, { proveedorId, sinDocumento: true }),
      }),
    );
  }
}
