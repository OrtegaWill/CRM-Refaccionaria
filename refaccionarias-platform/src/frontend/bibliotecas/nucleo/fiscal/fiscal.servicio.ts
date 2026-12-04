import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJES_FIS } from './fiscal.mensajes';
import type {
  CatalogoSat,
  Certificado,
  ClaveConcepto,
  ClaveFaltante,
  DatosDeClaveConcepto,
  DatosDeEmisor,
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

  obtenerPreparacion(): Promise<ResultadoApi<Preparacion>> {
    return this.leer('/preparacion');
  }

  obtenerEmisor(): Promise<ResultadoApi<Emisor>> {
    return this.leer('/emisor');
  }

  guardarEmisor(d: DatosDeEmisor, clave: string): Promise<ResultadoApi<Emisor>> {
    return this.poner('/emisor', d, clave);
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
