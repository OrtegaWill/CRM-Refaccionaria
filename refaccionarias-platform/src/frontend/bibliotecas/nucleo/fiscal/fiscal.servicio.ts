import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, from, map, switchMap, throwError } from 'rxjs';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJES_FIS } from './fiscal.mensajes';
import type {
  CatalogoSat,
  Certificado,
  ClaveConcepto,
  ClaveFaltante,
  Comprobante,
  ConsultaDeComprobantes,
  EstadoFiscalDeDocumento,
  PaginaDeComprobantes,
  PeticionDeCancelacion,
  PeticionDeComprobante,
  PeticionDeConsolidado,
  PeticionDeDescarte,
  PeticionDeResolucion,
  PeticionDeRevision,
  Revision,
  PeticionDeSustitucion,
  EmisionDeGlobal,
  PaginaDeCola,
  PeticionDeGlobal,
  PropuestaDeGlobal,
  VentaSinComprobante,
  ResultadoDeFacturar,
  DatosDeClaveConcepto,
  DatosDeEmisor,
  DatosDeProveedor,
  PruebaDeProveedor,
  ProveedorConfigurado,
  AmbienteDeProveedor,
  DatosDeFormaPagoFiscal,
  DatosDeImpuestoFiscal,
  DatosDeReceptorFiscal,
  DatosDeSucursalFiscal,
  DatosDeUnidadFiscal,
  Emisor,
  FormaPagoFiscal,
  ImpuestoFiscal,
  Lista,
  PaginaDeCatalogo,
  Preparacion,
  ReceptorFiscal,
  ResumenDeCatalogos,
  SubidaDeCertificado,
  SucursalFiscal,
  UnidadFiscal,
} from './fiscal.tipos';

const seg = encodeURIComponent;

/** Con `responseType: 'blob'` el cuerpo de un error también es un `Blob`: se convierte a su JSON. */
function errorLegible(e: unknown): Observable<never> {
  if (!(e instanceof HttpErrorResponse && e.error instanceof Blob)) return throwError(() => e);
  return from(e.error.text()).pipe(
    switchMap((t) => {
      let cuerpo: unknown = null;
      try {
        cuerpo = JSON.parse(t);
      } catch {
        cuerpo = null;
      }
      return throwError(
        () => new HttpErrorResponse({ error: cuerpo, status: e.status, url: e.url ?? undefined }),
      );
    }),
  );
}

/**
 * Cliente de la API de configuración de FIS (IT-068; SPEC-FIS-001 §6.1 punto 6). Una petición por método. Empresa y
 * sucursal salen de la sesión. Toda escritura lleva `Idempotency-Key`. No hay `DELETE`. Nada de esto se guarda en el
 * navegador ni se registra.
 */
@Injectable({ providedIn: 'root' })
export class FiscalServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/fis`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_FIS);
  }

  private leer<T>(ruta: string, params?: HttpParams): Promise<ResultadoApi<T>> {
    return this.llamar(this.http.get<T>(`${this.base}${ruta}`, { params }));
  }

  private poner<T>(ruta: string, cuerpo: unknown, clave: string): Promise<ResultadoApi<T>> {
    return this.llamar(this.http.put<T>(`${this.base}${ruta}`, cuerpo, conClave(clave)));
  }

  // ---- global, cola y pendientes ----

  propuestaDeGlobal(desde: string, hasta: string): Promise<ResultadoApi<PropuestaDeGlobal>> {
    return this.leer('/globales/propuesta', new HttpParams({ fromObject: { desde, hasta } }));
  }

  emitirGlobal(d: PeticionDeGlobal, clave: string): Promise<ResultadoApi<EmisionDeGlobal>> {
    return this.llamar(
      this.http.post<EmisionDeGlobal>(`${this.base}/globales`, d, conClave(clave)),
    );
  }

  /** Historial de globales de la sucursal, de la más reciente a la más antigua. Pide `fis.global.emitir`. */
  listarGlobales(c: {
    pagina: number;
    tamano: number;
  }): Promise<ResultadoApi<PaginaDeComprobantes>> {
    return this.leer('/globales', parametros(c));
  }

  ventasSinComprobante(
    desde: string,
    hasta: string,
  ): Promise<ResultadoApi<Lista<VentaSinComprobante>>> {
    return this.leer(
      '/documentos-sin-comprobante',
      new HttpParams({ fromObject: { desde, hasta } }),
    );
  }

  consultarCola(c: { pagina: number; tamano: number }): Promise<ResultadoApi<PaginaDeCola>> {
    return this.leer('/cola', parametros(c));
  }

  /** `version` es la del emisor. */
  reanudarCola(version: number, clave: string): Promise<ResultadoApi<Emisor>> {
    return this.llamar(
      this.http.post<Emisor>(`${this.base}/cola/reanudar`, { version }, conClave(clave)),
    );
  }

  // ---- comprobantes ----

  /** 201 responde el comprobante; 200, `{ yaExistia: true, comprobante }`. No espera al proveedor. */
  /** Solo lee: sin clave de idempotencia. */
  revisar(d: PeticionDeRevision): Promise<ResultadoApi<Revision>> {
    return this.llamar(this.http.post<Revision>(`${this.base}/comprobantes/revisar`, d));
  }

  facturar(d: PeticionDeComprobante, clave: string): Promise<ResultadoApi<ResultadoDeFacturar>> {
    return this.llamar(
      this.http
        .post<Comprobante | ResultadoDeFacturar>(`${this.base}/comprobantes`, d, conClave(clave))
        .pipe(map((r) => ('yaExistia' in r ? r : { yaExistia: false, comprobante: r }))),
    );
  }

  /** Factura consolidada (SPEC-VEN-004 §5): 201 responde el comprobante; 200, `{ yaExistia: true, comprobante }`. */
  consolidar(d: PeticionDeConsolidado, clave: string): Promise<ResultadoApi<ResultadoDeFacturar>> {
    return this.llamar(
      this.http
        .post<Comprobante | ResultadoDeFacturar>(
          `${this.base}/comprobantes/consolidado`,
          d,
          conClave(clave),
        )
        .pipe(map((r) => ('yaExistia' in r ? r : { yaExistia: false, comprobante: r }))),
    );
  }

  /** 200 con el comprobante en `cancelacionEnProceso`: la cola cancela después. */
  cancelar(
    id: string,
    d: PeticionDeCancelacion,
    clave: string,
  ): Promise<ResultadoApi<Comprobante>> {
    return this.llamar(
      this.http.post<Comprobante>(
        `${this.base}/comprobantes/${seg(id)}/cancelar`,
        d,
        conClave(clave),
      ),
    );
  }

  /** 201 responde el sustituto; 200, `{ yaExistia: true, comprobante }`. */
  sustituir(
    id: string,
    d: PeticionDeSustitucion,
    clave: string,
  ): Promise<ResultadoApi<ResultadoDeFacturar>> {
    return this.llamar(
      this.http
        .post<Comprobante | ResultadoDeFacturar>(
          `${this.base}/comprobantes/${seg(id)}/sustituir`,
          d,
          conClave(clave),
        )
        .pipe(map((r) => ('yaExistia' in r ? r : { yaExistia: false, comprobante: r }))),
    );
  }

  /** Retira de la cola un comprobante que consta que no se envió. */
  descartar(id: string, d: PeticionDeDescarte, clave: string): Promise<ResultadoApi<Comprobante>> {
    return this.accion(id, 'descartar', d, clave);
  }

  /** Consulta al proveedor un comprobante incierto; nunca envía a timbrar. */
  verificar(id: string, version: number, clave: string): Promise<ResultadoApi<Comprobante>> {
    return this.accion(id, 'verificar', { version }, clave);
  }

  /** La única puerta manual para un comprobante por confirmar que pide atención. */
  resolver(id: string, d: PeticionDeResolucion, clave: string): Promise<ResultadoApi<Comprobante>> {
    return this.accion(id, 'resolver', d, clave);
  }

  private accion(
    id: string,
    ruta: string,
    d: unknown,
    clave: string,
  ): Promise<ResultadoApi<Comprobante>> {
    return this.llamar(
      this.http.post<Comprobante>(
        `${this.base}/comprobantes/${seg(id)}/${ruta}`,
        d,
        conClave(clave),
      ),
    );
  }

  listarComprobantes(c: ConsultaDeComprobantes): Promise<ResultadoApi<PaginaDeComprobantes>> {
    return this.leer(
      '/comprobantes',
      parametros(c, {
        q: c.q,
        tipo: c.tipo,
        estado: c.estado,
        requiereAtencion: c.requiereAtencion,
        desde: c.desde,
        hasta: c.hasta,
      }),
    );
  }

  obtenerComprobante(id: string): Promise<ResultadoApi<Comprobante>> {
    return this.leer(`/comprobantes/${seg(id)}`);
  }

  estadoDeDocumento(documentoId: string): Promise<ResultadoApi<EstadoFiscalDeDocumento>> {
    return this.leer(`/documentos/${seg(documentoId)}`);
  }

  /** El PDF del comprobante (`GET /comprobantes/{id}/pdf`, SPEC-FIS-001 §6.1 P2). Un error llega como `Blob`. */
  descargarPdf(id: string): Promise<ResultadoApi<Blob>> {
    return this.llamar(
      this.http
        .get(`${this.base}/comprobantes/${seg(id)}/pdf`, { responseType: 'blob' })
        .pipe(catchError(errorLegible)),
    );
  }

  /** El XML timbrado, byte por byte. Un error llega como `Blob`: se lee antes de traducirlo. */
  descargarXml(id: string): Promise<ResultadoApi<Blob>> {
    return this.llamar(
      this.http
        .get(`${this.base}/comprobantes/${seg(id)}/xml`, { responseType: 'blob' })
        .pipe(catchError(errorLegible)),
    );
  }

  obtenerPreparacion(): Promise<ResultadoApi<Preparacion>> {
    return this.leer('/preparacion');
  }

  obtenerEmisor(): Promise<ResultadoApi<Emisor>> {
    return this.leer('/emisor');
  }

  guardarEmisor(d: DatosDeEmisor, clave: string): Promise<ResultadoApi<Emisor>> {
    return this.poner('/emisor', d, clave);
  }

  /** Solo escritura: la respuesta nunca trae la llave. Con `Idempotency-Key`. */
  guardarProveedor(
    d: DatosDeProveedor,
    clave: string,
  ): Promise<ResultadoApi<ProveedorConfigurado>> {
    return this.poner('/emisor/proveedor', d, clave);
  }

  /** No timbra ni guarda y no lleva clave de idempotencia: repetirla prueba de nuevo. */
  probarProveedor(ambiente: AmbienteDeProveedor): Promise<ResultadoApi<PruebaDeProveedor>> {
    return this.llamar(
      this.http.post<PruebaDeProveedor>(`${this.base}/emisor/proveedor/probar`, { ambiente }),
    );
  }

  obtenerSucursal(): Promise<ResultadoApi<SucursalFiscal>> {
    return this.leer('/sucursal');
  }

  guardarSucursal(d: DatosDeSucursalFiscal, clave: string): Promise<ResultadoApi<SucursalFiscal>> {
    return this.poner('/sucursal', d, clave);
  }

  listarCertificados(): Promise<ResultadoApi<Lista<Certificado>>> {
    return this.leer('/emisor/certificados');
  }

  /** Un solo `multipart` con `cer`, `key`, `contrasena` y `esDeSello` (punto 14). */
  subirCertificado(s: SubidaDeCertificado, clave: string): Promise<ResultadoApi<Certificado>> {
    const forma = new FormData();
    forma.append('cer', s.cer, s.cer.name);
    forma.append('key', s.key, s.key.name);
    forma.append('contrasena', s.contrasena);
    forma.append('esDeSello', String(s.esDeSello));
    return this.llamar(
      this.http.post<Certificado>(`${this.base}/emisor/certificados`, forma, conClave(clave)),
    );
  }

  retirarCertificado(
    id: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Certificado>> {
    return this.llamar(
      this.http.post<Certificado>(
        `${this.base}/emisor/certificados/${seg(id)}/retirar`,
        { version },
        conClave(clave),
      ),
    );
  }

  resumenDeCatalogos(): Promise<ResultadoApi<ResumenDeCatalogos>> {
    return this.leer('/catalogos');
  }

  buscarEnCatalogo(
    catalogo: CatalogoSat,
    c: { q: string; vigenteEn: string; pagina: number; tamano: number },
  ): Promise<ResultadoApi<PaginaDeCatalogo>> {
    return this.leer(
      `/catalogos/${seg(catalogo)}`,
      parametros(c, { q: c.q, vigenteEn: c.vigenteEn }),
    );
  }

  listarClaves(): Promise<ResultadoApi<Lista<ClaveConcepto>>> {
    return this.leer('/claves-concepto');
  }

  guardarClave(d: DatosDeClaveConcepto, clave: string): Promise<ResultadoApi<ClaveConcepto>> {
    return this.poner('/claves-concepto', d, clave);
  }

  /** Claves propias que ya no existen o vencieron en el catálogo vigente (punto 15). */
  listarClavesFaltantes(): Promise<ResultadoApi<{ readonly faltantes: readonly ClaveFaltante[] }>> {
    return this.leer('/claves-concepto/faltantes');
  }

  listarUnidades(): Promise<ResultadoApi<Lista<UnidadFiscal>>> {
    return this.leer('/unidades');
  }

  guardarUnidad(d: DatosDeUnidadFiscal, clave: string): Promise<ResultadoApi<UnidadFiscal>> {
    return this.poner('/unidades', d, clave);
  }

  listarImpuestos(): Promise<ResultadoApi<Lista<ImpuestoFiscal>>> {
    return this.leer('/impuestos');
  }

  guardarImpuesto(d: DatosDeImpuestoFiscal, clave: string): Promise<ResultadoApi<ImpuestoFiscal>> {
    return this.poner('/impuestos', d, clave);
  }

  listarFormasDePago(): Promise<ResultadoApi<Lista<FormaPagoFiscal>>> {
    return this.leer('/formas-pago');
  }

  guardarFormaDePago(
    d: DatosDeFormaPagoFiscal,
    clave: string,
  ): Promise<ResultadoApi<FormaPagoFiscal>> {
    return this.poner('/formas-pago', d, clave);
  }

  obtenerReceptor(terceroId: string): Promise<ResultadoApi<ReceptorFiscal>> {
    return this.leer(`/receptores/${seg(terceroId)}`);
  }

  guardarReceptor(
    terceroId: string,
    d: DatosDeReceptorFiscal,
    clave: string,
  ): Promise<ResultadoApi<ReceptorFiscal>> {
    return this.poner(`/receptores/${seg(terceroId)}`, d, clave);
  }
}
