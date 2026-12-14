import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, httpConPlazo, llamarApi, parametros } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJES_FIN } from './finanzas.mensajes';
import type {
  Abono,
  AbonoRegistrado,
  AplicacionDeSaldoFavorProveedor,
  CobroDeAbonoPeticion,
  ConsultaDeAbonos,
  ConsultaDePorCobrar,
  ConsultaDeSaldosFavor,
  ConsultaDeSaldosFavorProveedor,
  DatosDeLineaDeCredito,
  DocumentoPorCobrar,
  EstadoDeCuenta,
  EstadoDeCuentaProveedor,
  LineaDeCredito,
  ListaDeSaldosFavor,
  PagosReembolsables,
  PeriodoDeEstadoDeCuentaProveedor,
  PeticionDeAplicarSaldoFavorProveedor,
  PeticionDeReversaDeSaldoFavorProveedor,
  ReversaDeAbonoPeticion,
  ReversaDeAbonoRegistrada,
  SaldoFavorProveedor,
} from './finanzas.tipos';

const seg = encodeURIComponent;

export const CODIGO_SIN_LINEA = 'fin.credito.sin_linea';

/** Un motivo del catálogo de CORE. Los valores son del negocio y no se siembran. */
export interface MotivoDeFinanzas {
  readonly id: string;
  readonly clave: string;
  readonly descripcion: string;
  readonly activo?: boolean;
  readonly tipo?: string | null;
}

/**
 * Cliente de la API de FIN (IT-038; SPEC-FIN-001 §5.1). Una petición por método. Empresa, sucursal y turno salen de la
 * sesión. **El abono no entra por `/fin/abonos`** (esa ruta responde 405): entra por `POST /pos/cobros` con
 * `documentoTipo: "fin.abono"`, y su reversa devuelve el dinero por `POST /pos/reembolsos`. No hay `PUT`, `PATCH` ni `DELETE`
 * de documentos, abonos, aplicaciones ni saldos: se corrigen con una reversa. Ninguna petición lleva un saldo.
 *
 * Plazo (H8, DEC-214; IT-285): el abono y su reversa son dinero de caja y llevan el mismo límite de espera que caja (30 s; vencido
 * es «sin respuesta», nunca «no»). Solo ellos: sus pantallas ya anotan la ruta de la sonda (O1 de IT-267, IT-273), así que un 404
 * al consultar no basta para decir «no». Las lecturas de FIN siguen sin plazo.
 */
@Injectable({ providedIn: 'root' })
export class FinanzasServicio {
  private readonly http = inject(HttpClient);
  /** Solo para el abono y su reversa (`/pos/cobros` y `/pos/reembolsos`). */
  private readonly caja = httpConPlazo();
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/fin`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_FIN);
  }

  // ---- línea de crédito (`fin.credito.administrar`) ----

  /** La línea del cliente; `null` si no tiene (404 `fin.credito.sin_linea`): sin límite asignado no hay crédito. */
  async obtenerCredito(terceroId: string): Promise<ResultadoApi<LineaDeCredito | null>> {
    const r = await this.llamar(
      this.http.get<LineaDeCredito>(`${this.base}/creditos/${seg(terceroId)}`),
    );
    if (r.ok) return r;
    return r.error.codigo === CODIGO_SIN_LINEA ? { ok: true, valor: null } : r;
  }

  /** La primera vez crea (201) y después actualiza (200), con `version`. */
  guardarCredito(
    terceroId: string,
    d: DatosDeLineaDeCredito,
    clave: string,
  ): Promise<ResultadoApi<LineaDeCredito>> {
    return this.llamar(
      this.http.put<LineaDeCredito>(`${this.base}/creditos/${seg(terceroId)}`, d, conClave(clave)),
    );
  }

  // ---- documentos por cobrar y estado de cuenta ----

  listarPorCobrar(c: ConsultaDePorCobrar): Promise<ResultadoApi<Pagina<DocumentoPorCobrar>>> {
    const params = parametros(c, {
      terceroId: c.terceroId,
      estado: c.estado,
      vencidos: c.vencidos,
      desde: c.desde,
      hasta: c.hasta,
    });
    return this.llamar(
      this.http.get<Pagina<DocumentoPorCobrar>>(`${this.base}/por-cobrar`, { params }),
    );
  }

  obtenerDocumentoPorCobrar(id: string): Promise<ResultadoApi<DocumentoPorCobrar>> {
    return this.llamar(this.http.get<DocumentoPorCobrar>(`${this.base}/por-cobrar/${seg(id)}`));
  }

  estadoDeCuenta(
    terceroId: string,
    f: { desde?: string | null; hasta?: string | null } = {},
  ): Promise<ResultadoApi<EstadoDeCuenta>> {
    let params = new HttpParams();
    if (f.desde) params = params.set('desde', f.desde);
    if (f.hasta) params = params.set('hasta', f.hasta);
    return this.llamar(
      this.http.get<EstadoDeCuenta>(`${this.base}/por-cobrar/estado-cuenta/${seg(terceroId)}`, {
        params,
      }),
    );
  }

  // ---- abonos (`fin.abono.registrar`) ----

  listarAbonos(c: ConsultaDeAbonos): Promise<ResultadoApi<Pagina<Abono>>> {
    const params = parametros(c, {
      terceroId: c.terceroId,
      desde: c.desde,
      hasta: c.hasta,
      folio: c.folio,
    });
    return this.llamar(this.http.get<Pagina<Abono>>(`${this.base}/abonos`, { params }));
  }

  /** 200: el abono ya está registrado y aplicado (no se cobra de nuevo). 404: no se registró. */
  obtenerAbono(id: string): Promise<ResultadoApi<Abono>> {
    return this.llamar(this.http.get<Abono>(`${this.base}/abonos/${seg(id)}`));
  }

  /** El cobro del abono: un pago en el turno de quien atiende, que POS orquesta. */
  cobrarAbono(c: CobroDeAbonoPeticion, clave: string): Promise<ResultadoApi<AbonoRegistrado>> {
    return this.llamar(
      this.caja.post<AbonoRegistrado>(`${this.entorno.urlApi}/pos/cobros`, c, conClave(clave)),
    );
  }

  /** Los pagos del abono que se pueden devolver, para armar `reembolsos`. */
  pagosReembolsablesDeAbono(abonoId: string): Promise<ResultadoApi<PagosReembolsables>> {
    return this.llamar(
      this.http.get<PagosReembolsables>(
        `${this.entorno.urlApi}/pos/reembolsos/pagos-reembolsables`,
        {
          params: new HttpParams().set('documentoTipo', 'fin.abono').set('documentoId', abonoId),
        },
      ),
    );
  }

  /** Reversa total de un abono. El 428 de la reversa lo atiende el interceptor. */
  revertirAbono(
    d: ReversaDeAbonoPeticion,
    clave: string,
  ): Promise<ResultadoApi<ReversaDeAbonoRegistrada>> {
    return this.llamar(
      this.caja.post<ReversaDeAbonoRegistrada>(
        `${this.entorno.urlApi}/pos/reembolsos`,
        d,
        conClave(clave),
      ),
    );
  }

  // ---- saldos a favor (`fin.abono.registrar`) ----

  listarSaldosFavor(c: ConsultaDeSaldosFavor): Promise<ResultadoApi<ListaDeSaldosFavor>> {
    const params = parametros(c, { terceroId: c.terceroId, conSaldo: c.conSaldo });
    return this.llamar(this.http.get<ListaDeSaldosFavor>(`${this.base}/saldos-favor`, { params }));
  }

  // ---- saldos a favor de proveedor (IT-631; SPEC-FIN-002 §5.2) ----

  /** Con `fin.cxp.administrar` o `fin.cxp.consultar`. Solo los de la sucursal de la sesión. */
  listarSaldosFavorProveedor(
    c: ConsultaDeSaldosFavorProveedor,
  ): Promise<ResultadoApi<Pagina<SaldoFavorProveedor>>> {
    const params = parametros(c, { proveedorId: c.proveedorId, conSaldo: c.conSaldo });
    return this.llamar(
      this.http.get<Pagina<SaldoFavorProveedor>>(`${this.base}/saldos-favor-proveedor`, { params }),
    );
  }

  /** El saldo a favor con sus aplicaciones y reversas. */
  obtenerSaldoFavorProveedor(id: string): Promise<ResultadoApi<SaldoFavorProveedor>> {
    return this.llamar(
      this.http.get<SaldoFavorProveedor>(`${this.base}/saldos-favor-proveedor/${seg(id)}`),
    );
  }

  /** 201 con la aplicación. Un 409 `ya_registrado` trae la aplicación ya hecha con ese `operacionId`. */
  aplicarSaldoFavorProveedor(
    d: PeticionDeAplicarSaldoFavorProveedor,
    clave: string,
  ): Promise<ResultadoApi<AplicacionDeSaldoFavorProveedor>> {
    return this.llamar(
      this.http.post<AplicacionDeSaldoFavorProveedor>(
        `${this.base}/saldos-favor-proveedor/aplicar`,
        d,
        conClave(clave),
      ),
    );
  }

  /** Reversa total de una aplicación. El 428 (autorización de otra persona) lo atiende el interceptor. */
  revertirAplicacionDeSaldoFavorProveedor(
    aplicacionId: string,
    d: PeticionDeReversaDeSaldoFavorProveedor,
    clave: string,
  ): Promise<ResultadoApi<AplicacionDeSaldoFavorProveedor>> {
    return this.llamar(
      this.http.post<AplicacionDeSaldoFavorProveedor>(
        `${this.base}/saldos-favor-proveedor/aplicaciones/${seg(aplicacionId)}/revertir`,
        d,
        conClave(clave),
      ),
    );
  }

  // ---- estado de cuenta del proveedor (IT-636; SPEC-FIN-002 §5.2) ----

  /**
   * Con `fin.cxp.administrar` o `fin.cxp.consultar`. `desde` y `hasta` son instantes ISO (el servidor compara `fecha >= desde` y
   * `fecha < hasta`): la pantalla los arma con el día del equipo. Van en UTC («Z»): un «+hh:mm» llegaría como espacio.
   */
  estadoDeCuentaProveedor(
    proveedorId: string,
    f: PeriodoDeEstadoDeCuentaProveedor = {},
  ): Promise<ResultadoApi<EstadoDeCuentaProveedor>> {
    let params = new HttpParams();
    if (f.desde) params = params.set('desde', f.desde);
    if (f.hasta) params = params.set('hasta', f.hasta);
    return this.llamar(
      this.http.get<EstadoDeCuentaProveedor>(
        `${this.base}/por-pagar/estado-cuenta/${seg(proveedorId)}`,
        { params },
      ),
    );
  }

  // ---- catálogos de CORE ----

  /** Los motivos activos de un `tipo` (`reversaAbono`). Sin ninguno, la pantalla lo dice: no se inventa ninguno. */
  async listarMotivos(tipo: string): Promise<ResultadoApi<readonly MotivoDeFinanzas[]>> {
    const r = await this.llamar(
      this.http.get<Pagina<MotivoDeFinanzas>>(`${this.entorno.urlApi}/core/catalogos/motivos`, {
        params: parametros({ pagina: 1, tamano: 200 }, { activo: true, tipo }),
      }),
    );
    return r.ok
      ? { ok: true, valor: r.valor.datos.filter((m) => m.activo !== false && m.tipo === tipo) }
      : r;
  }
}
