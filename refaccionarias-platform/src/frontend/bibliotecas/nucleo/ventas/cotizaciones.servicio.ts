import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJES_COTIZACION } from './cotizaciones.mensajes';
import type {
  ConsultaDeCotizaciones,
  ConvertirCotizacionPeticion,
  Cotizacion,
  CotizacionPreparada,
  CrearCotizacionPeticion,
  EditarCotizacionPeticion,
  ElementoDeCotizacion,
  MotivoDeVentas,
  PerderCotizacionPeticion,
} from './cotizaciones.tipos';
import { MENSAJES_VEN } from './ventas.mensajes';

const seg = encodeURIComponent;
const MENSAJES = { ...MENSAJES_VEN, ...MENSAJES_COTIZACION };

/**
 * Cliente de la API de cotizaciones (IT-042; SPEC-VEN-002 §5.1). Una petición por método, con el contrato exacto. Empresa y
 * sucursal salen de la sesión. Toda escritura lleva `Idempotency-Key`; **convertir** es una preparación sin efecto: no la
 * lleva ni cambia la cotización (cambia al confirmar la venta). No hay `DELETE` de cotizaciones.
 */
@Injectable({ providedIn: 'root' })
export class CotizacionesServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/ven/cotizaciones`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES);
  }

  listar(c: ConsultaDeCotizaciones): Promise<ResultadoApi<Pagina<ElementoDeCotizacion>>> {
    const params = parametros(c, {
      folio: c.folio,
      clienteId: c.clienteId,
      estado: c.estado,
      porVencer: c.porVencer,
      desde: c.desde,
      hasta: c.hasta,
      creadaPor: c.creadaPor,
    });
    return this.llamar(this.http.get<Pagina<ElementoDeCotizacion>>(this.base, { params }));
  }

  obtener(id: string): Promise<ResultadoApi<Cotizacion>> {
    return this.llamar(this.http.get<Cotizacion>(`${this.base}/${seg(id)}`));
  }

  crear(c: CrearCotizacionPeticion, clave: string): Promise<ResultadoApi<Cotizacion>> {
    return this.llamar(this.http.post<Cotizacion>(this.base, c, conClave(clave)));
  }

  editar(
    id: string,
    c: EditarCotizacionPeticion,
    clave: string,
  ): Promise<ResultadoApi<Cotizacion>> {
    return this.llamar(this.http.put<Cotizacion>(`${this.base}/${seg(id)}`, c, conClave(clave)));
  }

  /** Preparación sin efecto: no cambia la cotización ni crea documento, y no pide idempotencia. */
  convertir(
    id: string,
    c: ConvertirCotizacionPeticion = {},
  ): Promise<ResultadoApi<CotizacionPreparada>> {
    return this.llamar(this.http.post<CotizacionPreparada>(`${this.base}/${seg(id)}/convertir`, c));
  }

  perder(
    id: string,
    c: PerderCotizacionPeticion,
    clave: string,
  ): Promise<ResultadoApi<Cotizacion>> {
    return this.llamar(
      this.http.post<Cotizacion>(`${this.base}/${seg(id)}/perder`, c, conClave(clave)),
    );
  }

  /** El PDF guardado de la cotización (reimprimir da el mismo documento). */
  pdf(id: string): Promise<ResultadoApi<Blob>> {
    return this.llamar(
      this.http.get(`${this.base}/${seg(id)}/pdf`, {
        responseType: 'blob',
        headers: { Accept: 'application/pdf' },
      }),
    );
  }

  /** Los motivos activos de un tipo del catálogo `motivos`: son del negocio y no se siembran ni se proponen. */
  async listarMotivos(tipo: string): Promise<ResultadoApi<readonly MotivoDeVentas[]>> {
    const r = await this.llamar(
      this.http.get<Pagina<MotivoDeVentas>>(`${this.entorno.urlApi}/core/catalogos/motivos`, {
        params: parametros({ pagina: 1, tamano: 200 }, { activo: true, tipo }),
      }),
    );
    return r.ok
      ? { ok: true, valor: r.valor.datos.filter((m) => m.activo !== false && m.tipo === tipo) }
      : r;
  }
}
