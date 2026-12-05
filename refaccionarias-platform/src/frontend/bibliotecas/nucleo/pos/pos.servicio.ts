import { HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, httpConPlazo, llamarApi, parametros } from '../comun/llamar-api';
import { type RutaDeSonda, sondarClave } from '../comun/sonda-de-clave';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJES_VEN } from '../ventas/ventas.mensajes';
import { MENSAJES_POS } from './pos.mensajes';
import type {
  Arqueo,
  CambioDeCaja,
  Caja,
  CobroPeticion,
  CobroRegistrado,
  Comprobante,
  ConsultaDePendientes,
  ConsultaDeTurnos,
  DatosDeArqueo,
  DatosDeCajaNueva,
  DatosDeCorte,
  DatosDeMovimiento,
  DatosDeReapertura,
  DatosDeTurnoNuevo,
  DatosDeVentaEnEspera,
  FormaDePago,
  FormatoDeComprobante,
  MotivoDeCaja,
  MovimientoDeCaja,
  PagoConsultado,
  PendienteDeCobro,
  RespuestaDeCorte,
  Turno,
  VentaConCobro,
  VentaConCobroPeticion,
  VentaEnEspera,
} from './pos.tipos';

const seg = encodeURIComponent;
const MENSAJES = { ...MENSAJES_VEN, ...MENSAJES_POS };

export const CODIGO_SIN_TURNO = 'pos.turno.no_abierto';

/**
 * Corte ciego (SPEC-POS-001 §5.1, FR-POS-007; criterio 5): con el turno abierto, **lo esperado no entra a la memoria de la
 * pantalla**, aunque el servidor lo mande. Se quita aquí, en el único lugar por donde pasa todo turno que se lee. Quien
 * tiene `pos.corte.autorizar_diferencia` lo ve en el corte ya cerrado, no antes.
 */
export function sinEsperadoSiAbierto(t: Turno): Turno {
  if (t.estado !== 'abierto' || t.resumen?.esperado === undefined) return t;
  const { esperado: _esperado, ...resumen } = t.resumen;
  void _esperado;
  return { ...t, resumen };
}

/** Un arqueo como lo ve el cajero: lo declarado y cuándo, nunca el esperado ni la diferencia. */
export function soloLoDeclarado(a: Arqueo): Arqueo {
  return { id: a.id, tipo: 'arqueo', declaradoEn: a.declaradoEn, declarado: a.declarado };
}

/**
 * Cliente de la API de POS (IT-033; SPEC-POS-001 §5.1). Una petición por método. Empresa, sucursal, turno y cajero salen de
 * la sesión. Toda escritura lleva `Idempotency-Key`; además cada cobro, movimiento, arqueo y corte lleva su identificador
 * generado por la terminal. No hay `PUT`, `PATCH` ni `DELETE` de pagos, movimientos ni cortes.
 */
@Injectable({ providedIn: 'root' })
export class PosServicio {
  private readonly http = httpConPlazo();
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/pos`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES);
  }

  // ---- catálogos de CORE que POS necesita (los valores son del negocio y no se siembran) ----

  /** Las formas de pago activas. Sin ninguna, la pantalla lo dice: no se inventa ninguna (criterio 7). */
  async listarFormasDePago(): Promise<ResultadoApi<readonly FormaDePago[]>> {
    const r = await this.llamar(
      this.http.get<Pagina<FormaDePago>>(`${this.entorno.urlApi}/core/catalogos/formas-pago`, {
        params: parametros({ pagina: 1, tamano: 200 }, { activo: true }),
      }),
    );
    return r.ok ? { ok: true, valor: r.valor.datos.filter((f) => f.activo !== false) } : r;
  }

  /** Los motivos de movimiento de caja (`tipo: "movimientoCaja"`). */
  async listarMotivosDeCaja(): Promise<ResultadoApi<readonly MotivoDeCaja[]>> {
    const r = await this.llamar(
      this.http.get<Pagina<MotivoDeCaja>>(`${this.entorno.urlApi}/core/catalogos/motivos`, {
        params: parametros({ pagina: 1, tamano: 200 }, { activo: true, tipo: 'movimientoCaja' }),
      }),
    );
    return r.ok
      ? {
          ok: true,
          valor: r.valor.datos.filter((m) => m.activo !== false && m.tipo === 'movimientoCaja'),
        }
      : r;
  }

  // ---- cajas ----

  listarCajas(c: {
    pagina: number;
    tamano: number;
    activa?: boolean | null;
  }): Promise<ResultadoApi<Pagina<Caja>>> {
    return this.llamar(
      this.http.get<Pagina<Caja>>(`${this.base}/cajas`, {
        params: parametros(c, { activa: c.activa }),
      }),
    );
  }

  crearCaja(d: DatosDeCajaNueva, clave: string): Promise<ResultadoApi<Caja>> {
    return this.llamar(this.http.post<Caja>(`${this.base}/cajas`, d, conClave(clave)));
  }

  editarCaja(id: string, c: CambioDeCaja, clave: string): Promise<ResultadoApi<Caja>> {
    return this.llamar(this.http.put<Caja>(`${this.base}/cajas/${seg(id)}`, c, conClave(clave)));
  }

  // ---- turnos ----

  /** El turno abierto de quien tiene la sesión; `null` si no tiene (404 `pos.turno.no_abierto`). */
  async turnoActual(): Promise<ResultadoApi<Turno | null>> {
    const r = await this.llamar(this.http.get<Turno>(`${this.base}/turnos/actual`));
    if (r.ok) return { ok: true, valor: sinEsperadoSiAbierto(r.valor) };
    return r.error.codigo === CODIGO_SIN_TURNO || r.error.clase === 'no-existe'
      ? { ok: true, valor: null }
      : r;
  }

  async abrirTurno(d: DatosDeTurnoNuevo, clave: string): Promise<ResultadoApi<Turno>> {
    const r = await this.llamar(this.http.post<Turno>(`${this.base}/turnos`, d, conClave(clave)));
    return r.ok ? { ok: true, valor: sinEsperadoSiAbierto(r.valor) } : r;
  }

  async listarTurnos(c: ConsultaDeTurnos): Promise<ResultadoApi<Pagina<Turno>>> {
    const params = parametros(c, {
      estado: c.estado,
      cajaId: c.cajaId,
      desde: c.desde,
      hasta: c.hasta,
    });
    const r = await this.llamar(this.http.get<Pagina<Turno>>(`${this.base}/turnos`, { params }));
    return r.ok
      ? { ok: true, valor: { ...r.valor, datos: r.valor.datos.map(sinEsperadoSiAbierto) } }
      : r;
  }

  async obtenerTurno(id: string): Promise<ResultadoApi<Turno>> {
    const r = await this.llamar(this.http.get<Turno>(`${this.base}/turnos/${seg(id)}`));
    return r.ok ? { ok: true, valor: sinEsperadoSiAbierto(r.valor) } : r;
  }

  listarMovimientos(turnoId: string, pagina = 1): Promise<ResultadoApi<Pagina<MovimientoDeCaja>>> {
    return this.llamar(
      this.http.get<Pagina<MovimientoDeCaja>>(`${this.base}/turnos/${seg(turnoId)}/movimientos`, {
        params: new HttpParams().set('pagina', pagina).set('tamano', 200),
      }),
    );
  }

  registrarMovimiento(
    turnoId: string,
    d: DatosDeMovimiento,
    clave: string,
  ): Promise<ResultadoApi<MovimientoDeCaja>> {
    return this.llamar(
      this.http.post<MovimientoDeCaja>(
        `${this.base}/turnos/${seg(turnoId)}/movimientos`,
        d,
        conClave(clave),
      ),
    );
  }

  async hacerArqueo(
    turnoId: string,
    d: DatosDeArqueo,
    clave: string,
  ): Promise<ResultadoApi<Arqueo>> {
    const r = await this.llamar(
      this.http.post<Arqueo>(`${this.base}/turnos/${seg(turnoId)}/arqueo`, d, conClave(clave)),
    );
    return r.ok ? { ok: true, valor: soloLoDeclarado(r.valor) } : r;
  }

  /** El 428 de la diferencia lo atiende el interceptor: reenvía con `autorizacionId` y la misma clave. */
  hacerCorte(
    turnoId: string,
    d: DatosDeCorte,
    clave: string,
  ): Promise<ResultadoApi<RespuestaDeCorte>> {
    return this.llamar(
      this.http.post<RespuestaDeCorte>(
        `${this.base}/turnos/${seg(turnoId)}/corte`,
        d,
        conClave(clave),
      ),
    );
  }

  reabrirTurno(turnoId: string, d: DatosDeReapertura, clave: string): Promise<ResultadoApi<Turno>> {
    return this.llamar(
      this.http.post<Turno>(`${this.base}/turnos/${seg(turnoId)}/reabrir`, d, conClave(clave)),
    );
  }

  /** Sonda de la clave (H8, DEC-214): la misma ruta y la misma clave, sin cuerpo. Ver `comun/sonda-de-clave.ts`. */
  sondar(ruta: RutaDeSonda, clave: string): Promise<ResultadoApi<unknown>> {
    return sondarClave(this.http, this.entorno.urlApi, ruta, clave);
  }

  // ---- cobro ----

  /** Venta de mostrador con cobro: confirmar y cobrar en una sola transacción. */
  cobrarVenta(c: VentaConCobroPeticion, clave: string): Promise<ResultadoApi<VentaConCobro>> {
    return this.llamar(this.http.post<VentaConCobro>(`${this.base}/ventas`, c, conClave(clave)));
  }

  /** Cobro de un documento ya confirmado. */
  cobrarDocumento(c: CobroPeticion, clave: string): Promise<ResultadoApi<CobroRegistrado>> {
    return this.llamar(this.http.post<CobroRegistrado>(`${this.base}/cobros`, c, conClave(clave)));
  }

  /** 200: el dinero ya está registrado (no se cobra de nuevo). 404 solo no basta para «no»: decide la sonda (SPEC-CORE-002 §5.1). */
  consultarPago(pagoId: string): Promise<ResultadoApi<PagoConsultado>> {
    return this.llamar(this.http.get<PagoConsultado>(`${this.base}/pagos/${seg(pagoId)}`));
  }

  listarPendientes(c: ConsultaDePendientes): Promise<ResultadoApi<Pagina<PendienteDeCobro>>> {
    const params = parametros(c, { q: c.q, desde: c.desde, hasta: c.hasta });
    return this.llamar(
      this.http.get<Pagina<PendienteDeCobro>>(`${this.base}/pendientes-cobro`, { params }),
    );
  }

  /**
   * Datos para imprimir. `copia=true` queda en bitácora como reimpresión: solo para reimprimir. `reembolsoPagoIds` son los
   * pagos de reembolso de **una** operación: el servidor marca cuáles son de ella (SPEC-POS-001 §5.1).
   */
  comprobante(
    documentoId: string,
    copia: boolean,
    formato: FormatoDeComprobante,
    reembolsoPagoIds: readonly string[] = [],
  ): Promise<ResultadoApi<Comprobante>> {
    let params = new HttpParams().set('copia', copia).set('formato', formato);
    for (const id of reembolsoPagoIds) params = params.append('reembolso', id);
    return this.llamar(
      this.http.get<Comprobante>(`${this.base}/comprobantes/${seg(documentoId)}`, { params }),
    );
  }

  // ---- venta en espera ----

  listarEnEspera(c: {
    pagina: number;
    tamano: number;
  }): Promise<ResultadoApi<Pagina<VentaEnEspera>>> {
    return this.llamar(
      this.http.get<Pagina<VentaEnEspera>>(`${this.base}/ventas-espera`, { params: parametros(c) }),
    );
  }

  guardarEnEspera(d: DatosDeVentaEnEspera, clave: string): Promise<ResultadoApi<VentaEnEspera>> {
    return this.llamar(
      this.http.post<VentaEnEspera>(`${this.base}/ventas-espera`, d, conClave(clave)),
    );
  }

  /** Recupera: responde con el carrito y lo elimina en la misma operación; la segunda terminal recibe 404. */
  recuperarDeEspera(id: string): Promise<ResultadoApi<VentaEnEspera>> {
    return this.llamar(this.http.delete<VentaEnEspera>(`${this.base}/ventas-espera/${seg(id)}`));
  }
}
