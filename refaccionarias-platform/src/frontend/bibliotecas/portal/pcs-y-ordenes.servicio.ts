import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import type {
  AccionSobrePc,
  FiltroDeOrdenes,
  OrdenDelPortal,
  OrdenEmitida,
  PcDelPortal,
} from './pcs-y-ordenes.tipos';
import { codigoDelError } from './portal.interceptor';
import {
  MENSAJES_ORDENES,
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
} from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * PCs y órdenes del portal (SPEC-SYN-003 §6; IT-678): una petición por método, nunca lanza. La empresa y el alcance salen
 * de la sesión del servidor; `sucursalId` y `estado` solo filtran. Revocar pide repetir el segundo factor: lo resuelve el
 * interceptor (si se cancela llega el 403 `portal.sesion.confirmar`). Estas rutas no leen `Idempotency-Key`.
 */
@Injectable({ providedIn: 'root' })
export class PcsYOrdenesServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  async pcs(sucursalId: string): Promise<ResultadoDelPortal<readonly PcDelPortal[]>> {
    const r = await this.llamar(
      this.http.get<{ elementos: PcDelPortal[] }>(
        `${this.base}/sucursales/${encodeURIComponent(sucursalId)}/pcs`,
      ),
    );
    return r.ok ? { ok: true, valor: r.valor.elementos } : r;
  }

  /** 202 con la orden pendiente: la PC cambia cuando la sucursal se conecte. */
  ordenar(pcId: string, accion: AccionSobrePc): Promise<ResultadoDelPortal<OrdenEmitida>> {
    const ruta = accion === 'revocar' ? 'revocar' : 'suspender';
    return this.llamar(
      this.http.post<OrdenEmitida>(`${this.base}/pcs/${encodeURIComponent(pcId)}/${ruta}`, {}),
    );
  }

  async ordenes(filtro: FiltroDeOrdenes): Promise<ResultadoDelPortal<readonly OrdenDelPortal[]>> {
    let params = new HttpParams();
    if (filtro.sucursalId) params = params.set('sucursalId', filtro.sucursalId);
    if (filtro.estado) params = params.set('estado', filtro.estado);
    const r = await this.llamar(
      this.http.get<{ elementos: OrdenDelPortal[] }>(`${this.base}/ordenes`, { params }),
    );
    return r.ok ? { ok: true, valor: r.valor.elementos } : r;
  }

  cancelar(ordenId: string): Promise<ResultadoDelPortal<OrdenDelPortal>> {
    return this.llamar(
      this.http.delete<OrdenDelPortal>(`${this.base}/ordenes/${encodeURIComponent(ordenId)}`),
    );
  }

  private async llamar<T>(peticion: Observable<T>): Promise<ResultadoDelPortal<T>> {
    try {
      return { ok: true, valor: await firstValueFrom(peticion) };
    } catch (e) {
      return { ok: false, error: traducir(e) };
    }
  }
}

function traducir(e: unknown): ErrorDelPortal {
  if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
  if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
  const codigo = codigoDelError(e);
  const cuerpo = e.error as { mensaje?: unknown } | null;
  const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
  const conocido = codigo
    ? (MENSAJES_ORDENES[codigo] ?? MENSAJES_ORGANIZACION[codigo] ?? MENSAJES_PORTAL[codigo])
    : undefined;
  return { estado: e.status, codigo, mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR };
}
