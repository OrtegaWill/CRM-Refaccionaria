import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '@nucleo/administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import type { OrdenDetalle } from '@nucleo/taller';
import { MENSAJES_SURTIDO } from './surtido.mensajes';
import type {
  AjusteDeRequerido,
  AsignacionDeOrden,
  ConsultaDePendientes,
  ConsumoPorClasificar,
  ConsumosClasificados,
  Devolver,
  EntregaDeRefaccion,
  Entregar,
  LineaDeOrden,
  MovimientoDeRefaccion,
  PendienteDeSurtir,
  Reingresar,
  Reingreso,
  Reservas,
  SolicitudDeSurtido,
  Sustitucion,
  Sustituir,
} from './surtido.tipos';

const seg = encodeURIComponent;

/** Surtido, devolución, sustitución y cancelación. Una petición por método; toda escritura lleva `Idempotency-Key`. */
@Injectable({ providedIn: 'root' })
export class SurtidoServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/tal`;
  }
  private orden(id: string): string {
    return `${this.base}/ordenes/${seg(id)}`;
  }
  private linea(ordenId: string, lineaId: string): string {
    return `${this.orden(ordenId)}/lineas/${seg(lineaId)}`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_SURTIDO);
  }

  private escribir<T>(url: string, cuerpo: unknown, clave: string): Promise<ResultadoApi<T>> {
    return this.llamar(this.http.post<T>(url, cuerpo, conClave(clave)));
  }

  pendientes(c: ConsultaDePendientes): Promise<ResultadoApi<Pagina<PendienteDeSurtir>>> {
    const params = parametros(c, {
      q: c.q,
      ordenId: c.ordenId,
      solicitadas: c.solicitadas,
    });
    return this.llamar(
      this.http.get<Pagina<PendienteDeSurtir>>(`${this.base}/surtido-pendiente`, { params }),
    );
  }

  lineas(ordenId: string): Promise<ResultadoApi<{ readonly elementos: readonly LineaDeOrden[] }>> {
    return this.llamar(
      this.http.get<{ elementos: LineaDeOrden[] }>(`${this.orden(ordenId)}/lineas`),
    );
  }

  entregas(
    ordenId: string,
    lineaId: string,
  ): Promise<ResultadoApi<{ readonly elementos: readonly EntregaDeRefaccion[] }>> {
    return this.llamar(
      this.http.get<{ elementos: EntregaDeRefaccion[] }>(
        `${this.linea(ordenId, lineaId)}/entregas`,
      ),
    );
  }

  asignaciones(ordenId: string): Promise<ResultadoApi<Pagina<AsignacionDeOrden>>> {
    const params = parametros({ pagina: 1, tamano: 200 });
    return this.llamar(
      this.http.get<Pagina<AsignacionDeOrden>>(`${this.orden(ordenId)}/asignaciones`, { params }),
    );
  }

  entregar(ordenId: string, lineaId: string, d: Entregar, clave: string) {
    return this.escribir<MovimientoDeRefaccion>(
      `${this.linea(ordenId, lineaId)}/entregas`,
      d,
      clave,
    );
  }

  /** La pieza que vuelve después del cierre (SPEC-TAL-004 §6.1 punto 9; IT-602). */
  reingresar(ordenId: string, d: Reingresar, clave: string) {
    return this.escribir<Reingreso>(`${this.orden(ordenId)}/reingresos`, d, clave);
  }

  devolver(ordenId: string, lineaId: string, d: Devolver, clave: string) {
    return this.escribir<MovimientoDeRefaccion>(
      `${this.linea(ordenId, lineaId)}/devoluciones`,
      d,
      clave,
    );
  }

  solicitar(ordenId: string, lineas: readonly string[], clave: string) {
    return this.escribir<SolicitudDeSurtido>(
      `${this.orden(ordenId)}/solicitudes-surtido`,
      { lineas },
      clave,
    );
  }

  completarReservas(ordenId: string, clave: string) {
    return this.escribir<Reservas>(`${this.orden(ordenId)}/completar-reservas`, null, clave);
  }

  ajustarRequerido(
    ordenId: string,
    lineaId: string,
    d: { cantidadNoRequerida: number; motivo: string; version: number },
    clave: string,
  ) {
    return this.escribir<AjusteDeRequerido>(
      `${this.linea(ordenId, lineaId)}/ajustar-requerido`,
      d,
      clave,
    );
  }

  sustituir(ordenId: string, lineaId: string, d: Sustituir, clave: string) {
    return this.escribir<Sustitucion>(`${this.linea(ordenId, lineaId)}/sustituir`, d, clave);
  }

  cancelar(ordenId: string, d: { motivo: string; version: number }, clave: string) {
    return this.escribir<OrdenDetalle>(`${this.orden(ordenId)}/cancelar`, d, clave);
  }

  clasificarConsumo(
    ordenId: string,
    d: { consumos: readonly ConsumoPorClasificar[]; version: number },
    clave: string,
  ) {
    return this.escribir<ConsumosClasificados>(
      `${this.orden(ordenId)}/clasificar-consumo`,
      d,
      clave,
    );
  }
}
