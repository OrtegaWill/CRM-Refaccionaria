import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, httpConPlazo, llamarApi, parametros } from '../comun/llamar-api';
import { type RutaDeSonda, sondarClave } from '../comun/sonda-de-clave';
import { ENTORNO } from '../configuracion/entorno';
import type { MotivoDeVentas } from './cotizaciones.tipos';
import { MENSAJES_DEVOLUCION } from './devoluciones.mensajes';
import type {
  AplicarSaldoFavorPeticion,
  CalcularDevolucionPeticion,
  CalculoDeDevolucion,
  CancelarVentaPeticion,
  ConsultaDeDevoluciones,
  DevolucionRegistrada,
  ElementoDeDevolucion,
  PagosReembolsables,
  ReembolsarPeticion,
  ReembolsoRegistrado,
  RegistrarDevolucionPeticion,
  SaldoFavorAplicado,
  VentaCancelada,
} from './devoluciones.tipos';
import { MENSAJES_VEN } from './ventas.mensajes';

const seg = encodeURIComponent;
const MENSAJES = { ...MENSAJES_VEN, ...MENSAJES_DEVOLUCION };

/**
 * Cliente de la API de cancelaciones y devoluciones (IT-042; SPEC-VEN-003 §5.1) y de los reembolsos de caja que las acompañan
 * (`/pos/reembolsos`, SPEC-POS-001 §5.1). Todo dinero sale por POS: con dinero de caja que devolver, la operación va por
 * `reembolsar`; sin él, por `cancelar` o `registrarDevolucion`. **Calcular es de solo lectura** (sin clave y sin 428). Toda
 * escritura lleva `Idempotency-Key`, y cada operación su identificador de terminal. No hay `PUT`, `PATCH` ni `DELETE`
 * (BR-CORE-005). Los anticipos son de E2 y no están aquí.
 */
@Injectable({ providedIn: 'root' })
export class DevolucionesServicio {
  private readonly http = httpConPlazo();
  /**
   * Aplicar saldo a favor va **sin plazo** (O2 de la revisión de IT-267): no tiene diario ni sonda, y su diálogo, cerrado en
   * «por confirmar» y abierto de nuevo, sale con otro `aplicacionId` y otra clave; un plazo vencido mientras el servidor
   * sigue trabajando permitiría aplicar el saldo dos veces. Se espera la respuesta, como antes de IT-267.
   */
  private readonly httpSinPlazo = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get ven(): string {
    return `${this.entorno.urlApi}/ven`;
  }
  private get pos(): string {
    return `${this.entorno.urlApi}/pos`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES);
  }

  /** Sonda de la clave (H8, DEC-214): la misma ruta y la misma clave, sin cuerpo. Ver `comun/sonda-de-clave.ts`. */
  sondar(ruta: RutaDeSonda, clave: string): Promise<ResultadoApi<unknown>> {
    return sondarClave(this.http, this.entorno.urlApi, ruta, clave);
  }

  /** Cuánto se devuelve y qué hace falta: lo calcula el servidor, la pantalla solo lo muestra. */
  calcular(c: CalcularDevolucionPeticion): Promise<ResultadoApi<CalculoDeDevolucion>> {
    return this.llamar(this.http.post<CalculoDeDevolucion>(`${this.ven}/devoluciones/calcular`, c));
  }

  registrarDevolucion(
    c: RegistrarDevolucionPeticion,
    clave: string,
  ): Promise<ResultadoApi<DevolucionRegistrada>> {
    return this.llamar(
      this.http.post<DevolucionRegistrada>(`${this.ven}/devoluciones`, c, conClave(clave)),
    );
  }

  /** 200: la devolución se registró (con su id del diario local se recupera una respuesta perdida). 404: no. */
  obtenerDevolucion(id: string): Promise<ResultadoApi<ElementoDeDevolucion>> {
    return this.llamar(this.http.get<ElementoDeDevolucion>(`${this.ven}/devoluciones/${seg(id)}`));
  }

  listarDevoluciones(
    c: ConsultaDeDevoluciones,
  ): Promise<ResultadoApi<Pagina<ElementoDeDevolucion>>> {
    const params = parametros(c, {
      documentoId: c.documentoId,
      folio: c.folio,
      clienteId: c.clienteId,
      desde: c.desde,
      hasta: c.hasta,
    });
    return this.llamar(
      this.http.get<Pagina<ElementoDeDevolucion>>(`${this.ven}/devoluciones`, { params }),
    );
  }

  /** Cancelar sin dinero de caja que devolver (sin pagos, a crédito o ya absorbido). */
  cancelar(
    documentoId: string,
    c: CancelarVentaPeticion,
    clave: string,
  ): Promise<ResultadoApi<VentaCancelada>> {
    return this.llamar(
      this.http.post<VentaCancelada>(
        `${this.ven}/documentos/${seg(documentoId)}/cancelar`,
        c,
        conClave(clave),
      ),
    );
  }

  /** Los pagos que se pueden devolver de un documento, con lo reembolsable de cada uno. Sin esperado ni montos de corte. */
  pagosReembolsables(documentoId: string): Promise<ResultadoApi<PagosReembolsables>> {
    return this.llamar(
      this.http.get<PagosReembolsables>(`${this.pos}/reembolsos/pagos-reembolsables`, {
        params: new HttpParams()
          .set('documentoTipo', 'ven.documento')
          .set('documentoId', documentoId),
      }),
    );
  }

  /** Cancelar o devolver con dinero de caja: el reembolso es un pago negativo en el turno de quien atiende. */
  reembolsar(c: ReembolsarPeticion, clave: string): Promise<ResultadoApi<ReembolsoRegistrado>> {
    return this.llamar(
      this.http.post<ReembolsoRegistrado>(`${this.pos}/reembolsos`, c, conClave(clave)),
    );
  }

  /** 200: el pago negativo existe, **el dinero ya se devolvió**. 404 solo no basta para «no»: decide la sonda (SPEC-CORE-002 §5.1). */
  consultarPago(pagoId: string): Promise<ResultadoApi<{ readonly pagoId: string }>> {
    return this.llamar(this.http.get<{ pagoId: string }>(`${this.pos}/pagos/${seg(pagoId)}`));
  }

  aplicarSaldoFavor(
    documentoId: string,
    c: AplicarSaldoFavorPeticion,
    clave: string,
  ): Promise<ResultadoApi<SaldoFavorAplicado>> {
    return this.llamar(
      this.httpSinPlazo.post<SaldoFavorAplicado>(
        `${this.ven}/documentos/${seg(documentoId)}/aplicar-saldo-favor`,
        c,
        conClave(clave),
      ),
    );
  }

  /** Los motivos activos de un tipo (`cancelacionVenta`, `devolucionVenta`): del negocio, no se siembran. */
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
