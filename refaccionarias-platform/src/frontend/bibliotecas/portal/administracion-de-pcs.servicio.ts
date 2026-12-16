import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import type {
  CajaDelPortal,
  CuerpoDeReasignar,
  CuerpoDeRenombrar,
} from './administracion-de-pcs.tipos';
import type { OrdenEmitida } from './pcs-y-ordenes.tipos';
import { codigoDelError } from './portal.interceptor';
import {
  MENSAJES_ADMINISTRACION_DE_PCS,
  MENSAJES_ORDENES,
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
} from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Renombrar, reactivar y asignar caja a una PC (IT-696). Una petición por método, nunca lanza. Cada escritura responde 202
 * con la orden pendiente: la PC cambia cuando la sucursal se conecte. Reactivar pide repetir el segundo factor (lo resuelve
 * el interceptor; si se cancela llega `portal.sesion.confirmar`). Estas rutas no leen `Idempotency-Key`.
 */
@Injectable({ providedIn: 'root' })
export class AdministracionDePcsServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  async cajas(sucursalId: string): Promise<ResultadoDelPortal<readonly CajaDelPortal[]>> {
    const r = await this.llamar(
      this.http.get<{ elementos: CajaDelPortal[] }>(
        `${this.base}/sucursales/${encodeURIComponent(sucursalId)}/cajas`,
      ),
    );
    return r.ok ? { ok: true, valor: r.valor.elementos } : r;
  }

  renombrar(pcId: string, nombre: string): Promise<ResultadoDelPortal<OrdenEmitida>> {
    const cuerpo: CuerpoDeRenombrar = { nombre };
    return this.llamar(this.http.post<OrdenEmitida>(`${this.ruta(pcId)}/renombrar`, cuerpo));
  }

  reactivar(pcId: string): Promise<ResultadoDelPortal<OrdenEmitida>> {
    return this.llamar(this.http.post<OrdenEmitida>(`${this.ruta(pcId)}/reactivar`, {}));
  }

  /** `null` quita la caja de la PC: siempre se manda `cajaId`. */
  reasignar(pcId: string, cajaId: string | null): Promise<ResultadoDelPortal<OrdenEmitida>> {
    const cuerpo: CuerpoDeReasignar = { cajaId };
    return this.llamar(this.http.post<OrdenEmitida>(`${this.ruta(pcId)}/reasignar`, cuerpo));
  }

  private ruta(pcId: string): string {
    return `${this.base}/pcs/${encodeURIComponent(pcId)}`;
  }

  private async llamar<T>(peticion: Observable<T>): Promise<ResultadoDelPortal<T>> {
    try {
      return { ok: true, valor: await firstValueFrom(peticion) };
    } catch (e) {
      return { ok: false, error: traducir(e) };
    }
  }
}

/** Decide por el `codigo` del cuerpo, nunca por el estado HTTP; el campo del 422 va a su campo. */
function traducir(e: unknown): ErrorDelPortal {
  if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
  if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
  const codigo = codigoDelError(e);
  const cuerpo = e.error as { mensaje?: unknown; detalle?: unknown } | null;
  const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
  const conocido = codigo
    ? (MENSAJES_ADMINISTRACION_DE_PCS[codigo] ??
      MENSAJES_ORDENES[codigo] ??
      MENSAJES_ORGANIZACION[codigo] ??
      MENSAJES_PORTAL[codigo])
    : undefined;
  const campos: Record<string, string> = {};
  if (Array.isArray(cuerpo?.detalle))
    for (const d of cuerpo.detalle as { campo?: unknown; mensaje?: unknown }[])
      if (typeof d.campo === 'string' && typeof d.mensaje === 'string' && !campos[d.campo])
        campos[d.campo] = d.mensaje;
  return {
    estado: e.status,
    codigo,
    mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR,
    ...(Object.keys(campos).length ? { campos } : {}),
  };
}
