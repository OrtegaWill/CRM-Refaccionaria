import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ENTORNO } from '../configuracion/entorno';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { MENSAJES_CAT } from './catalogo.mensajes';
import type {
  CambioDeClasificacion,
  CambioDeConcepto,
  CambioDeLista,
  CambioMasivo,
  Clasificacion,
  Concepto,
  ConsultaDeConceptos,
  ConsultaDePrecios,
  DatosDeClasificacion,
  DatosDeConceptoNuevo,
  DatosDeLista,
  DatosDePrecio,
  Importacion,
  ListaDePrecios,
  NombreDeClasificacion,
  Precio,
  RenglonDeHistorialDeConcepto,
  RespuestaDeCambioMasivo,
  RespuestaDePrecio,
} from './catalogo.tipos';

/** Un segmento de la ruta: se codifica para que un id raro no cambie la ruta. */
const seg = encodeURIComponent;

/**
 * Cliente de la API de CAT (IT-024; SPEC-CAT-001 §5.1). Una petición por método, con el contrato exacto:
 * `PUT` con `version`, las acciones con `version` en el cuerpo, listas con `datos`. Empresa y sucursal
 * salen de la sesión. Toda escritura lleva `Idempotency-Key`, el cambio masivo y la importación también.
 * No hay `DELETE` ni `PUT` de precio: un precio programado se cancela con `POST /{id}/cancelar`.
 * Un precio bajo el costo responde 428; el interceptor de autorización abre el diálogo y reenvía.
 */
@Injectable({ providedIn: 'root' })
export class CatalogoServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/cat`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_CAT);
  }

  // ---- conceptos ----

  listarConceptos(c: ConsultaDeConceptos): Promise<ResultadoApi<Pagina<Concepto>>> {
    const params = parametros(c, {
      q: c.q,
      tipo: c.tipo,
      estado: c.estado,
      categoriaId: c.categoriaId,
      marcaId: c.marcaId,
      codigo: c.codigo,
    });
    return this.llamar(this.http.get<Pagina<Concepto>>(`${this.base}/conceptos`, { params }));
  }

  obtenerConcepto(id: string): Promise<ResultadoApi<Concepto>> {
    return this.llamar(this.http.get<Concepto>(`${this.base}/conceptos/${seg(id)}`));
  }

  crearConcepto(d: DatosDeConceptoNuevo, clave: string): Promise<ResultadoApi<Concepto>> {
    return this.llamar(this.http.post<Concepto>(`${this.base}/conceptos`, d, conClave(clave)));
  }

  editarConcepto(id: string, c: CambioDeConcepto, clave: string): Promise<ResultadoApi<Concepto>> {
    return this.llamar(
      this.http.put<Concepto>(`${this.base}/conceptos/${seg(id)}`, c, conClave(clave)),
    );
  }

  desactivarConcepto(
    id: string,
    motivo: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Concepto>> {
    return this.llamar(
      this.http.post<Concepto>(
        `${this.base}/conceptos/${seg(id)}/desactivar`,
        { motivo, version },
        conClave(clave),
      ),
    );
  }

  /** Reactivar un concepto: `POST /{id}/reactivar` (DEC-115, punto 4). */
  reactivarConcepto(id: string, version: number, clave: string): Promise<ResultadoApi<Concepto>> {
    return this.llamar(
      this.http.post<Concepto>(
        `${this.base}/conceptos/${seg(id)}/reactivar`,
        { version },
        conClave(clave),
      ),
    );
  }

  historialDeConcepto(
    id: string,
    p: { pagina: number; tamano: number },
  ): Promise<ResultadoApi<Pagina<RenglonDeHistorialDeConcepto>>> {
    return this.llamar(
      this.http.get<Pagina<RenglonDeHistorialDeConcepto>>(
        `${this.base}/conceptos/${seg(id)}/historial`,
        {
          params: parametros(p),
        },
      ),
    );
  }

  // ---- clasificaciones: categorías, marcas y unidades de medida ----

  listarClasificacion(
    nombre: NombreDeClasificacion,
    p: { pagina: number; tamano: number; activo?: boolean | null; padreId?: string | null },
  ): Promise<ResultadoApi<Pagina<Clasificacion>>> {
    const params = parametros(p, { activo: p.activo, padreId: p.padreId });
    return this.llamar(this.http.get<Pagina<Clasificacion>>(`${this.base}/${nombre}`, { params }));
  }

  crearClasificacion(
    nombre: NombreDeClasificacion,
    d: DatosDeClasificacion,
    clave: string,
  ): Promise<ResultadoApi<Clasificacion>> {
    return this.llamar(this.http.post<Clasificacion>(`${this.base}/${nombre}`, d, conClave(clave)));
  }

  editarClasificacion(
    nombre: NombreDeClasificacion,
    id: string,
    c: CambioDeClasificacion,
    clave: string,
  ): Promise<ResultadoApi<Clasificacion>> {
    return this.llamar(
      this.http.put<Clasificacion>(`${this.base}/${nombre}/${seg(id)}`, c, conClave(clave)),
    );
  }

  // ---- listas de precios ----

  listarListas(p: {
    pagina: number;
    tamano: number;
    activa?: boolean | null;
  }): Promise<ResultadoApi<Pagina<ListaDePrecios>>> {
    return this.llamar(
      this.http.get<Pagina<ListaDePrecios>>(`${this.base}/listas-precio`, {
        params: parametros(p, { activa: p.activa }),
      }),
    );
  }

  crearLista(d: DatosDeLista, clave: string): Promise<ResultadoApi<ListaDePrecios>> {
    return this.llamar(
      this.http.post<ListaDePrecios>(`${this.base}/listas-precio`, d, conClave(clave)),
    );
  }

  editarLista(id: string, c: CambioDeLista, clave: string): Promise<ResultadoApi<ListaDePrecios>> {
    return this.llamar(
      this.http.put<ListaDePrecios>(`${this.base}/listas-precio/${seg(id)}`, c, conClave(clave)),
    );
  }

  // ---- precios ----

  listarPrecios(c: ConsultaDePrecios): Promise<ResultadoApi<Pagina<Precio>>> {
    const params = parametros(c, {
      conceptoId: c.conceptoId,
      listaPrecioId: c.listaPrecioId,
      vigenteEn: c.vigenteEn,
    });
    return this.llamar(this.http.get<Pagina<Precio>>(`${this.base}/precios`, { params }));
  }

  /** Puede responder 428 (precio bajo el costo): el interceptor lo atiende y reenvía con `autorizacionId`. */
  crearPrecio(d: DatosDePrecio, clave: string): Promise<ResultadoApi<RespuestaDePrecio>> {
    return this.llamar(
      this.http.post<RespuestaDePrecio>(`${this.base}/precios`, d, conClave(clave)),
    );
  }

  /** Cancela un precio programado que aún no entra en vigor (DEC-116 CAT, decisión 4). */
  cancelarPrecio(id: string, motivo: string | null, clave: string): Promise<ResultadoApi<Precio>> {
    return this.llamar(
      this.http.post<Precio>(
        `${this.base}/precios/${seg(id)}/cancelar`,
        motivo ? { motivo } : {},
        conClave(clave),
      ),
    );
  }

  cambioMasivo(c: CambioMasivo, clave: string): Promise<ResultadoApi<RespuestaDeCambioMasivo>> {
    return this.llamar(
      this.http.post<RespuestaDeCambioMasivo>(
        `${this.base}/precios/cambio-masivo`,
        c,
        conClave(clave),
      ),
    );
  }

  // ---- importación ----

  importar(
    archivo: File,
    simular: boolean,
    clave: string,
    huella?: string,
  ): Promise<ResultadoApi<Importacion>> {
    const datos = new FormData();
    datos.append('archivo', archivo, archivo.name);
    datos.append('simular', String(simular));
    if (huella) datos.append('huella', huella);
    return this.llamar(
      this.http.post<Importacion>(`${this.base}/importaciones`, datos, conClave(clave)),
    );
  }

  /** `GET /cat/importaciones/plantilla` (`cat.producto.administrar`): CSV en UTF-8 con BOM, solo con los encabezados. */
  descargarPlantilla(): Promise<ResultadoApi<Blob>> {
    return this.llamar(
      this.http.get(`${this.base}/importaciones/plantilla`, { responseType: 'blob' }),
    );
  }

  listarImportaciones(p: {
    pagina: number;
    tamano: number;
  }): Promise<ResultadoApi<Pagina<Importacion>>> {
    return this.llamar(
      this.http.get<Pagina<Importacion>>(`${this.base}/importaciones`, { params: parametros(p) }),
    );
  }

  obtenerImportacion(
    id: string,
    p: { pagina: number; tamano: number },
  ): Promise<ResultadoApi<Importacion>> {
    return this.llamar(
      this.http.get<Importacion>(`${this.base}/importaciones/${seg(id)}`, {
        params: parametros(p),
      }),
    );
  }
}
