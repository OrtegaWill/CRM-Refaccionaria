import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import {
  CODIGO_TAL_DESHABILITADO,
  MENSAJES_TAL,
  MENSAJE_TAL_DESHABILITADO,
} from './taller.mensajes';
import type {
  Aceptacion,
  AbrirOrden,
  BorradorDeRecepcion,
  CamposDeRecepcion,
  ConsultaDeOrdenes,
  DatosDeLista,
  DatosDeRecepcion,
  EntradaDeBitacora,
  ListaDeVerificacion,
  OrdenAbierta,
  OrdenDetalle,
  OrdenResumen,
  RecepcionGuardada,
} from './taller.tipos';

const seg = encodeURIComponent;

/**
 * Cliente de la API de TAL (SPEC-TAL-001 §6.1, punto 4). Una petición por método; toda escritura lleva
 * `Idempotency-Key`. Empresa y sucursal salen de la sesión. Las fotografías y la firma suben por
 * `ArchivosServicio` (`/core/archivos`) con las entidades `tal_orden_*`.
 */
@Injectable({ providedIn: 'root' })
export class TallerServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/tal`;
  }

  private async llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    const r = await llamarApi(p, MENSAJES_TAL);
    if (!r.ok && r.error.codigo === CODIGO_TAL_DESHABILITADO)
      return { ok: false, error: { ...r.error, mensaje: MENSAJE_TAL_DESHABILITADO } };
    return r;
  }

  abrirOrden(cuerpo: AbrirOrden, clave: string): Promise<ResultadoApi<OrdenAbierta>> {
    return this.llamar(
      this.http.post<OrdenAbierta>(`${this.base}/ordenes`, cuerpo, conClave(clave)),
    );
  }

  listarOrdenes(c: ConsultaDeOrdenes): Promise<ResultadoApi<Pagina<OrdenResumen>>> {
    const params = parametros(c, { q: c.q, estado: c.estado, abiertas: c.abiertas });
    return this.llamar(this.http.get<Pagina<OrdenResumen>>(`${this.base}/ordenes`, { params }));
  }

  obtenerOrden(id: string): Promise<ResultadoApi<OrdenDetalle>> {
    return this.llamar(this.http.get<OrdenDetalle>(`${this.base}/ordenes/${seg(id)}`));
  }

  bitacora(
    id: string,
    pagina: number,
    tamano: number,
  ): Promise<ResultadoApi<Pagina<EntradaDeBitacora>>> {
    const params = parametros({ pagina, tamano });
    return this.llamar(
      this.http.get<Pagina<EntradaDeBitacora>>(`${this.base}/ordenes/${seg(id)}/bitacora`, {
        params,
      }),
    );
  }

  obtenerRecepcion(id: string): Promise<ResultadoApi<RecepcionGuardada>> {
    return this.llamar(
      this.http.get<RecepcionGuardada>(`${this.base}/ordenes/${seg(id)}/recepcion`),
    );
  }

  editarRecepcion(
    id: string,
    d: DatosDeRecepcion & { readonly version: number },
    clave: string,
  ): Promise<ResultadoApi<RecepcionGuardada>> {
    return this.llamar(
      this.http.put<RecepcionGuardada>(
        `${this.base}/ordenes/${seg(id)}/recepcion`,
        d,
        conClave(clave),
      ),
    );
  }

  aceptar(id: string, a: Aceptacion, clave: string): Promise<ResultadoApi<OrdenDetalle>> {
    return this.llamar(
      this.http.post<OrdenDetalle>(
        `${this.base}/ordenes/${seg(id)}/recepcion/aceptacion`,
        a,
        conClave(clave),
      ),
    );
  }

  /** Comprobante de recepción en PDF (con la marca provisional que pone el servidor). */
  comprobante(id: string): Promise<ResultadoApi<Blob>> {
    return this.llamar(
      this.http.get(`${this.base}/ordenes/${seg(id)}/recepcion/pdf`, { responseType: 'blob' }),
    );
  }

  // ---- borradores ----

  listarBorradores(): Promise<ResultadoApi<readonly BorradorDeRecepcion[]>> {
    return this.llamar(
      this.http.get<readonly BorradorDeRecepcion[]>(`${this.base}/recepciones-borrador`),
    );
  }

  guardarBorrador(
    id: string,
    d: { titulo: string; contenido: Readonly<Record<string, unknown>> },
    clave: string,
  ): Promise<ResultadoApi<BorradorDeRecepcion>> {
    return this.llamar(
      this.http.put<BorradorDeRecepcion>(
        `${this.base}/recepciones-borrador/${seg(id)}`,
        d,
        conClave(clave),
      ),
    );
  }

  borrarBorrador(id: string, clave: string): Promise<ResultadoApi<unknown>> {
    return this.llamar(
      this.http.delete(`${this.base}/recepciones-borrador/${seg(id)}`, conClave(clave)),
    );
  }

  // ---- configuración ----

  listarListas(): Promise<ResultadoApi<Pagina<ListaDeVerificacion>>> {
    const params = new HttpParams().set('pagina', 1).set('tamano', 200);
    return this.llamar(
      this.http.get<Pagina<ListaDeVerificacion>>(`${this.base}/listas-verificacion`, { params }),
    );
  }

  crearLista(d: DatosDeLista, clave: string): Promise<ResultadoApi<ListaDeVerificacion>> {
    return this.llamar(
      this.http.post<ListaDeVerificacion>(`${this.base}/listas-verificacion`, d, conClave(clave)),
    );
  }

  editarLista(
    id: string,
    d: DatosDeLista,
    clave: string,
  ): Promise<ResultadoApi<ListaDeVerificacion>> {
    return this.llamar(
      this.http.put<ListaDeVerificacion>(
        `${this.base}/listas-verificacion/${seg(id)}`,
        d,
        conClave(clave),
      ),
    );
  }

  obtenerCampos(tipoUnidadId: string): Promise<ResultadoApi<CamposDeRecepcion>> {
    return this.llamar(
      this.http.get<CamposDeRecepcion>(`${this.base}/campos-recepcion/${seg(tipoUnidadId)}`),
    );
  }

  guardarCampos(
    tipoUnidadId: string,
    d: Pick<CamposDeRecepcion, 'campos'>,
    clave: string,
  ): Promise<ResultadoApi<CamposDeRecepcion>> {
    return this.llamar(
      this.http.put<CamposDeRecepcion>(
        `${this.base}/campos-recepcion/${seg(tipoUnidadId)}`,
        d,
        conClave(clave),
      ),
    );
  }
}
