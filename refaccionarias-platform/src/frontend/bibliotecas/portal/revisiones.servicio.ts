import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { codigoDelError } from './portal.interceptor';
import {
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
} from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import type { FiltroDeRevisiones, Revision } from './revisiones.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Cola de revisión del portal (SPEC-SYN-003 §6, fila Revisión; SPEC-SYN-002 §8.4): una petición por método, nunca lanza.
 * El alcance sale de la sesión del servidor; `sucursalId` y `motivo` solo filtran. Estas rutas no leen `Idempotency-Key`.
 */
@Injectable({ providedIn: 'root' })
export class RevisionesServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  async listar(filtro: FiltroDeRevisiones): Promise<ResultadoDelPortal<readonly Revision[]>> {
    let params = new HttpParams();
    if (filtro.sucursalId) params = params.set('sucursalId', filtro.sucursalId);
    if (filtro.motivo) params = params.set('motivo', filtro.motivo);
    const r = await this.llamar(
      this.http.get<{ elementos: Revision[] }>(`${this.base}/revisiones`, { params }),
    );
    return r.ok ? { ok: true, valor: r.valor.elementos } : r;
  }

  /** Puede responder bien con la revisión todavía abierta: se mira `estado`. */
  reintentar(id: string, nota: string): Promise<ResultadoDelPortal<Revision>> {
    return this.llamar(
      this.http.post<Revision>(`${this.base}/revisiones/${encodeURIComponent(id)}/reintentar`, {
        nota,
      }),
    );
  }

  descartar(id: string, nota: string): Promise<ResultadoDelPortal<Revision>> {
    return this.llamar(
      this.http.post<Revision>(`${this.base}/revisiones/${encodeURIComponent(id)}/resolver`, {
        resolucion: 'descartar',
        nota,
      }),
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
  const conocido = codigo ? (MENSAJES_ORGANIZACION[codigo] ?? MENSAJES_PORTAL[codigo]) : undefined;
  return { estado: e.status, codigo, mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR };
}
