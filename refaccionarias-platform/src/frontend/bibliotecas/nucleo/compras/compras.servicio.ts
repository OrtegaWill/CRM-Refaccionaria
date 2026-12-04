import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJES_COM } from './compras.mensajes';
import type {
  AccionDeCompra,
  CambioDeProductoProveedor,
  Compra,
  ConsultaDeCompras,
  ConsultaDeCostos,
  ConsultaDeDevoluciones,
  ConsultaDeProductosProveedor,
  CostoHistorial,
  CuerpoDeRecepcion,
  DatosDeCompraNueva,
  DatosDeCorreccion,
  DatosDeDevolucionNueva,
  DatosDeProductoProveedorNuevo,
  Devolucion,
  ProductoProveedor,
  Recepcion,
} from './compras.tipos';

const seg = encodeURIComponent;

/** Un motivo del catálogo de CORE. Los valores son del negocio y no se siembran. */
export interface MotivoDeCompras {
  readonly id: string;
  readonly clave: string;
  readonly descripcion: string;
  readonly activo?: boolean;
  readonly tipo?: string | null;
}

/**
 * Cliente de la API de COM (IT-038; SPEC-COM-001 §5.1). Una petición por método. Empresa y sucursal salen de la sesión. Toda
 * escritura lleva `Idempotency-Key`; además la terminal genera el `compraId`, el `recepcionId`, el `correccionId` y el
 * `devolucionId`, que la base impide repetir. No hay `DELETE` de nada ni `PUT` de recepciones o devoluciones: se corrigen con
 * otra recepción. Un 428 (recibir de más, corregir) lo atiende el interceptor, que abre el diálogo y reenvía con
 * `autorizacionId` y la misma clave.
 */
@Injectable({ providedIn: 'root' })
export class ComprasServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/com`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_COM);
  }

  // ---- productos por proveedor ----

  listarProductosProveedor(
    c: ConsultaDeProductosProveedor,
  ): Promise<ResultadoApi<Pagina<ProductoProveedor>>> {
    const params = parametros(c, {
      proveedorId: c.proveedorId,
      conceptoId: c.conceptoId,
      q: c.q,
      activo: c.activo,
    });
    return this.llamar(
      this.http.get<Pagina<ProductoProveedor>>(`${this.base}/productos-proveedor`, { params }),
    );
  }

  obtenerProductoProveedor(id: string): Promise<ResultadoApi<ProductoProveedor>> {
    return this.llamar(
      this.http.get<ProductoProveedor>(`${this.base}/productos-proveedor/${seg(id)}`),
    );
  }

  crearProductoProveedor(
    d: DatosDeProductoProveedorNuevo,
    clave: string,
  ): Promise<ResultadoApi<ProductoProveedor>> {
    return this.llamar(
      this.http.post<ProductoProveedor>(`${this.base}/productos-proveedor`, d, conClave(clave)),
    );
  }

  /** Se desactiva con `activo: false`: no hay `DELETE`. */
  cambiarProductoProveedor(
    id: string,
    d: CambioDeProductoProveedor,
    clave: string,
  ): Promise<ResultadoApi<ProductoProveedor>> {
    return this.llamar(
      this.http.put<ProductoProveedor>(
        `${this.base}/productos-proveedor/${seg(id)}`,
        d,
        conClave(clave),
      ),
    );
  }

  // ---- compras ----

  listarCompras(c: ConsultaDeCompras): Promise<ResultadoApi<Pagina<Compra>>> {
    const params = parametros(c, {
      folio: c.folio,
      proveedorId: c.proveedorId,
      estado: c.estado,
      documentoProveedor: c.documentoProveedor,
      conceptoId: c.conceptoId,
      pendientesDeRecibir: c.pendientesDeRecibir,
      desde: c.desde,
      hasta: c.hasta,
    });
    return this.llamar(this.http.get<Pagina<Compra>>(`${this.base}/compras`, { params }));
  }

  obtenerCompra(id: string): Promise<ResultadoApi<Compra>> {
    return this.llamar(this.http.get<Compra>(`${this.base}/compras/${seg(id)}`));
  }

  /** Con `recepcionInmediata`, la compra y su recepción se registran juntas: las dos o ninguna. */
  registrarCompra(d: DatosDeCompraNueva, clave: string): Promise<ResultadoApi<Compra>> {
    return this.llamar(this.http.post<Compra>(`${this.base}/compras`, d, conClave(clave)));
  }

  cancelarCompra(id: string, d: AccionDeCompra, clave: string): Promise<ResultadoApi<Compra>> {
    return this.llamar(
      this.http.post<Compra>(`${this.base}/compras/${seg(id)}/cancelar`, d, conClave(clave)),
    );
  }

  cerrarCompra(id: string, d: AccionDeCompra, clave: string): Promise<ResultadoApi<Compra>> {
    return this.llamar(
      this.http.post<Compra>(`${this.base}/compras/${seg(id)}/cerrar`, d, conClave(clave)),
    );
  }

  // ---- recepciones ----

  listarRecepciones(compraId: string): Promise<ResultadoApi<Pagina<Recepcion>>> {
    return this.llamar(
      this.http.get<Pagina<Recepcion>>(`${this.base}/compras/${seg(compraId)}/recepciones`, {
        params: parametros({ pagina: 1, tamano: 200 }),
      }),
    );
  }

  /** 200: la recepción se registró (no se reenvía). 404: no. Es lo que se consulta tras una respuesta perdida. */
  obtenerRecepcion(id: string): Promise<ResultadoApi<Recepcion>> {
    return this.llamar(this.http.get<Recepcion>(`${this.base}/recepciones/${seg(id)}`));
  }

  registrarRecepcion(
    compraId: string,
    d: CuerpoDeRecepcion,
    clave: string,
  ): Promise<ResultadoApi<Recepcion>> {
    return this.llamar(
      this.http.post<Recepcion>(
        `${this.base}/compras/${seg(compraId)}/recepciones`,
        d,
        conClave(clave),
      ),
    );
  }

  corregirRecepcion(
    recepcionId: string,
    d: DatosDeCorreccion,
    clave: string,
  ): Promise<ResultadoApi<Recepcion>> {
    return this.llamar(
      this.http.post<Recepcion>(
        `${this.base}/recepciones/${seg(recepcionId)}/corregir`,
        d,
        conClave(clave),
      ),
    );
  }

  // ---- devoluciones a proveedor ----

  listarDevoluciones(c: ConsultaDeDevoluciones): Promise<ResultadoApi<Pagina<Devolucion>>> {
    const params = parametros(c, { proveedorId: c.proveedorId, desde: c.desde, hasta: c.hasta });
    return this.llamar(this.http.get<Pagina<Devolucion>>(`${this.base}/devoluciones`, { params }));
  }

  /** 200: la salida ya se hizo. 404: no. */
  obtenerDevolucion(id: string): Promise<ResultadoApi<Devolucion>> {
    return this.llamar(this.http.get<Devolucion>(`${this.base}/devoluciones/${seg(id)}`));
  }

  registrarDevolucion(d: DatosDeDevolucionNueva, clave: string): Promise<ResultadoApi<Devolucion>> {
    return this.llamar(this.http.post<Devolucion>(`${this.base}/devoluciones`, d, conClave(clave)));
  }

  // ---- historial de costo (`cat.costo.consultar`) ----

  listarCostos(c: ConsultaDeCostos): Promise<ResultadoApi<Pagina<CostoHistorial>>> {
    const params = parametros(c, {
      proveedorId: c.proveedorId,
      conceptoId: c.conceptoId,
      desde: c.desde,
      hasta: c.hasta,
    });
    return this.llamar(
      this.http.get<Pagina<CostoHistorial>>(`${this.base}/costos-historial`, { params }),
    );
  }

  // ---- catálogos de CORE ----

  /** Los motivos activos de un `tipo`. Sin ninguno, la pantalla lo dice: no se inventa ninguno. */
  async listarMotivos(tipo: string): Promise<ResultadoApi<readonly MotivoDeCompras[]>> {
    const r = await this.llamar(
      this.http.get<Pagina<MotivoDeCompras>>(`${this.entorno.urlApi}/core/catalogos/motivos`, {
        params: parametros({ pagina: 1, tamano: 200 }, { activo: true, tipo }),
      }),
    );
    return r.ok
      ? { ok: true, valor: r.valor.datos.filter((m) => m.activo !== false && m.tipo === tipo) }
      : r;
  }
}
