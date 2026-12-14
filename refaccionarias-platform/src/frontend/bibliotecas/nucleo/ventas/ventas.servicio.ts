import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, httpConPlazo, llamarApi, parametros } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJES_VEN } from './ventas.mensajes';
import type {
  CalculoDePrecios,
  CalcularPreciosPeticion,
  CambioDeRegla,
  ConfirmarVentaPeticion,
  ConsultaDeConsumosPorUnidad,
  ConsultaDeDocumentos,
  ConsultaDeReglas,
  DatosDeReglaNueva,
  DocumentoDetalle,
  ElementoDeDocumento,
  PaginaDeConsumosPorUnidad,
  ReglaDeDescuento,
  VentaConfirmada,
} from './ventas.tipos';

const seg = encodeURIComponent;

/**
 * Cliente de la API de VEN (IT-033; SPEC-VEN-001 §6.1). Una petición por método, con el contrato exacto. Empresa, sucursal,
 * vendedor y turno salen de la sesión: ninguna petición los lleva. Calcular es de solo lectura (sin clave de idempotencia
 * y sin 428); toda escritura lleva `Idempotency-Key`. No hay `PUT`, `PATCH` ni `DELETE` de documentos (BR-CORE-005).
 */
@Injectable({ providedIn: 'root' })
export class VentasServicio {
  private readonly http = httpConPlazo();
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/ven`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_VEN);
  }

  /** Lo que calcula el servidor: precio, descuento, impuestos y total. La pantalla solo lo muestra. */
  calcular(c: CalcularPreciosPeticion): Promise<ResultadoApi<CalculoDePrecios>> {
    return this.llamar(this.http.post<CalculoDePrecios>(`${this.base}/precios/calcular`, c));
  }

  /** Documento sin cobro inmediato: queda pendiente de cobro (`aCredito: false`). */
  confirmarPendiente(
    c: ConfirmarVentaPeticion,
    clave: string,
  ): Promise<ResultadoApi<VentaConfirmada>> {
    return this.llamar(
      this.http.post<VentaConfirmada>(`${this.base}/documentos`, c, conClave(clave)),
    );
  }

  listarDocumentos(c: ConsultaDeDocumentos): Promise<ResultadoApi<Pagina<ElementoDeDocumento>>> {
    const params = parametros(c, {
      folio: c.folio,
      clienteId: c.clienteId,
      estado: c.estado,
      desde: c.desde,
      hasta: c.hasta,
      pendienteDeCobro: c.pendienteDeCobro,
      aCredito: c.aCredito,
    });
    return this.llamar(
      this.http.get<Pagina<ElementoDeDocumento>>(`${this.base}/documentos`, { params }),
    );
  }

  /** 200: el documento se confirmó (con su id del diario local se recupera una respuesta perdida). 404: no. */
  obtenerDocumento(id: string): Promise<ResultadoApi<DocumentoDetalle>> {
    return this.llamar(this.http.get<DocumentoDetalle>(`${this.base}/documentos/${seg(id)}`));
  }

  /** Consumos por unidad del cliente (SPEC-VEN-004 §5): solo lectura, con los totales de todo el filtro. */
  consultarConsumosPorUnidad(
    c: ConsultaDeConsumosPorUnidad,
  ): Promise<ResultadoApi<PaginaDeConsumosPorUnidad>> {
    const params = parametros(c, {
      clienteId: c.clienteId,
      unidadId: c.unidadId,
      desde: c.desde,
      hasta: c.hasta,
    });
    return this.llamar(
      this.http.get<PaginaDeConsumosPorUnidad>(`${this.base}/consumos-por-unidad`, { params }),
    );
  }

  // ---- reglas de descuento (cat.precio.administrar) ----

  listarReglas(c: ConsultaDeReglas): Promise<ResultadoApi<Pagina<ReglaDeDescuento>>> {
    const params = parametros(c, { tipo: c.tipo, activa: c.activa, vigenteEn: c.vigenteEn });
    return this.llamar(
      this.http.get<Pagina<ReglaDeDescuento>>(`${this.base}/reglas-descuento`, { params }),
    );
  }

  crearRegla(d: DatosDeReglaNueva, clave: string): Promise<ResultadoApi<ReglaDeDescuento>> {
    return this.llamar(
      this.http.post<ReglaDeDescuento>(`${this.base}/reglas-descuento`, d, conClave(clave)),
    );
  }

  editarRegla(
    id: string,
    c: CambioDeRegla,
    clave: string,
  ): Promise<ResultadoApi<ReglaDeDescuento>> {
    return this.llamar(
      this.http.put<ReglaDeDescuento>(
        `${this.base}/reglas-descuento/${seg(id)}`,
        c,
        conClave(clave),
      ),
    );
  }
}
