import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ENTORNO } from '../configuracion/entorno';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { MENSAJES_SYN } from '../dispositivo/syn.mensajes';
import { MENSAJES_CAT } from './catalogo.mensajes';
import type {
  CambioDeClasificacion,
  CambioDeConcepto,
  CambioDeEquivalencia,
  CambioDeImpuesto,
  CambioDeLista,
  CambioMasivo,
  Clasificacion,
  Concepto,
  ConsultaDeConceptos,
  ConsultaDePrecios,
  ConsultaDePreciosDeSucursal,
  DatosDeAltaUrgente,
  DatosDeClasificacion,
  DatosDeConceptoNuevo,
  DatosDeEquivalencia,
  DatosDeImpuesto,
  DatosDeLista,
  DatosDeMargen,
  DatosDePoliticaDePrecioSucursal,
  DatosDePrecio,
  DatosDePrecioDeSucursal,
  Equivalencia,
  Impuesto,
  Importacion,
  ListaDePrecios,
  MargenMinimo,
  NombreDeClasificacion,
  PoliticaDePrecioSucursal,
  Precio,
  PrecioDeSucursal,
  PrecioFueraDePolitica,
  RenglonDeHistorialDeConcepto,
  RespuestaDeAltaUrgente,
  RespuestaDeCambioMasivo,
  RespuestaDePrecio,
  RespuestaDePrecioDeSucursal,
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

  /** Las escrituras de un dato de la empresa también pueden responder 409 `syn.dato.lo_administra_el_central`. */
  private llamarConCentral<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, { ...MENSAJES_CAT, ...MENSAJES_SYN });
  }

  // ---- política y precios de sucursal (IT-600; SPEC-CAT-002 §5) ----

  /** `cat.precio.administrar` con alcance de empresa. */
  listarPoliticasDeSucursal(p: {
    pagina: number;
    tamano: number;
    listaPrecioId?: string | null;
  }): Promise<ResultadoApi<Pagina<PoliticaDePrecioSucursal>>> {
    return this.llamar(
      this.http.get<Pagina<PoliticaDePrecioSucursal>>(`${this.base}/politicas-precio-sucursal`, {
        params: parametros(p, { listaPrecioId: p.listaPrecioId }),
      }),
    );
  }

  /** `PUT`: crea la política de (lista, categoría) o la cambia con `version` (409 `core.version_obsoleta`). */
  fijarPoliticaDeSucursal(
    d: DatosDePoliticaDePrecioSucursal,
    clave: string,
  ): Promise<ResultadoApi<PoliticaDePrecioSucursal>> {
    return this.llamarConCentral(
      this.http.put<PoliticaDePrecioSucursal>(
        `${this.base}/politicas-precio-sucursal`,
        d,
        conClave(clave),
      ),
    );
  }

  /** Solo de la sucursal de la sesión; exige `conceptoId` o `listaPrecioId`. */
  listarPreciosDeSucursal(
    c: ConsultaDePreciosDeSucursal,
  ): Promise<ResultadoApi<Pagina<PrecioDeSucursal>>> {
    const params = parametros(c, {
      conceptoId: c.conceptoId,
      listaPrecioId: c.listaPrecioId,
      vigenteEn: c.vigenteEn,
    });
    return this.llamar(
      this.http.get<Pagina<PrecioDeSucursal>>(`${this.base}/precios-sucursal`, { params }),
    );
  }

  /** Los de la sucursal de la sesión que no se aplicarían (DV2-12); `cat.precio_sucursal.administrar`. */
  listarPreciosFueraDePolitica(p: {
    pagina: number;
    tamano: number;
  }): Promise<ResultadoApi<Pagina<PrecioFueraDePolitica>>> {
    return this.llamar(
      this.http.get<Pagina<PrecioFueraDePolitica>>(
        `${this.base}/precios-sucursal/fuera-de-politica`,
        {
          params: parametros(p),
        },
      ),
    );
  }

  /** Puede responder 428 (bajo el costo): el interceptor autoriza y reenvía con la misma clave. */
  crearPrecioDeSucursal(
    d: DatosDePrecioDeSucursal,
    clave: string,
  ): Promise<ResultadoApi<RespuestaDePrecioDeSucursal>> {
    return this.llamar(
      this.http.post<RespuestaDePrecioDeSucursal>(
        `${this.base}/precios-sucursal`,
        d,
        conClave(clave),
      ),
    );
  }

  /** Cancela un precio de sucursal programado que aún no entra en vigor. */
  cancelarPrecioDeSucursal(
    id: string,
    motivo: string | null,
    clave: string,
  ): Promise<ResultadoApi<PrecioDeSucursal>> {
    return this.llamar(
      this.http.post<PrecioDeSucursal>(
        `${this.base}/precios-sucursal/${seg(id)}/cancelar`,
        motivo ? { motivo } : {},
        conClave(clave),
      ),
    );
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

  /** Con enlace vigente; puede responder 428 (precio bajo el costo), que atiende el interceptor (SPEC-CAT-003 §5). */
  altaUrgente(d: DatosDeAltaUrgente, clave: string): Promise<ResultadoApi<RespuestaDeAltaUrgente>> {
    return this.llamar(
      this.http.post<RespuestaDeAltaUrgente>(
        `${this.base}/conceptos/alta-urgente`,
        d,
        conClave(clave),
      ),
    );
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

  // ---- impuestos (`/cat/impuestos`) ----

  listarImpuestos(p: {
    pagina: number;
    tamano: number;
    activo?: boolean | null;
  }): Promise<ResultadoApi<Pagina<Impuesto>>> {
    return this.llamar(
      this.http.get<Pagina<Impuesto>>(`${this.base}/impuestos`, {
        params: parametros(p, { activo: p.activo }),
      }),
    );
  }

  crearImpuesto(d: DatosDeImpuesto, clave: string): Promise<ResultadoApi<Impuesto>> {
    return this.llamar(this.http.post<Impuesto>(`${this.base}/impuestos`, d, conClave(clave)));
  }

  editarImpuesto(id: string, c: CambioDeImpuesto, clave: string): Promise<ResultadoApi<Impuesto>> {
    return this.llamar(
      this.http.put<Impuesto>(`${this.base}/impuestos/${seg(id)}`, c, conClave(clave)),
    );
  }

  // ---- margen mínimo (`/cat/margenes-minimos`, solo con `cat.costo.consultar`) ----

  listarMargenes(p: {
    pagina: number;
    tamano: number;
    conceptoId?: string | null;
    categoriaId?: string | null;
  }): Promise<ResultadoApi<Pagina<MargenMinimo>>> {
    return this.llamar(
      this.http.get<Pagina<MargenMinimo>>(`${this.base}/margenes-minimos`, {
        params: parametros(p, { conceptoId: p.conceptoId, categoriaId: p.categoriaId }),
      }),
    );
  }

  /** `PUT`: crea el margen o, si ya existe, lo cambia (con `version`). */
  fijarMargen(d: DatosDeMargen, clave: string): Promise<ResultadoApi<MargenMinimo>> {
    return this.llamar(
      this.http.put<MargenMinimo>(`${this.base}/margenes-minimos`, d, conClave(clave)),
    );
  }

  // ---- equivalencias de un concepto (`/cat/conceptos/{id}/equivalencias`) ----

  listarEquivalencias(
    conceptoId: string,
    p: { pagina: number; tamano: number },
  ): Promise<ResultadoApi<Pagina<Equivalencia>>> {
    return this.llamar(
      this.http.get<Pagina<Equivalencia>>(
        `${this.base}/conceptos/${seg(conceptoId)}/equivalencias`,
        { params: parametros(p) },
      ),
    );
  }

  crearEquivalencia(
    conceptoId: string,
    d: DatosDeEquivalencia,
    clave: string,
  ): Promise<ResultadoApi<Equivalencia>> {
    return this.llamar(
      this.http.post<Equivalencia>(
        `${this.base}/conceptos/${seg(conceptoId)}/equivalencias`,
        d,
        conClave(clave),
      ),
    );
  }

  editarEquivalencia(
    conceptoId: string,
    id: string,
    c: CambioDeEquivalencia,
    clave: string,
  ): Promise<ResultadoApi<Equivalencia>> {
    return this.llamar(
      this.http.put<Equivalencia>(
        `${this.base}/conceptos/${seg(conceptoId)}/equivalencias/${seg(id)}`,
        c,
        conClave(clave),
      ),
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
