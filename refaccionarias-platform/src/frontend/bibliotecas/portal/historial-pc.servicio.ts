import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  MENSAJE_HISTORIAL_NO_EXISTE,
  MENSAJE_HISTORIAL_SIN_PERMISO,
  TAMANO_DE_PAGINA,
  TAMANO_MAXIMO,
  type PaginaDeHistorial,
} from './historial-pc.tipos';
import { codigoDelError } from './portal.interceptor';
import { MENSAJE_SERVIDOR, MENSAJE_SIN_RED } from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Historial de accesos de una PC (IT-698; IT-695): una petición por método, nunca lanza, sin caché. La primera página
 * no manda `antesDe`; las siguientes mandan el cursor `siguiente` tal cual lo dio el servidor. `tamano` nunca pasa de 200.
 */
@Injectable({ providedIn: 'root' })
export class HistorialPcServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  async pagina(
    pcId: string,
    antesDe: string | null = null,
    tamano: number = TAMANO_DE_PAGINA,
  ): Promise<ResultadoDelPortal<PaginaDeHistorial>> {
    let params = new HttpParams().set('tamano', Math.min(Math.max(1, tamano), TAMANO_MAXIMO));
    if (antesDe) params = params.set('antesDe', antesDe);
    try {
      const r = await firstValueFrom(
        this.http.get<PaginaDeHistorial>(`${this.base}/pcs/${encodeURIComponent(pcId)}/historial`, {
          params,
        }),
      );
      return { ok: true, valor: { elementos: r.elementos, siguiente: r.siguiente ?? null } };
    } catch (e) {
      return { ok: false, error: traducir(e) };
    }
  }
}

function traducir(e: unknown): ErrorDelPortal {
  if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
  if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
  const codigo = codigoDelError(e);
  if (e.status === 403) return { estado: 403, codigo, mensaje: MENSAJE_HISTORIAL_SIN_PERMISO };
  if (e.status === 404) return { estado: 404, codigo, mensaje: MENSAJE_HISTORIAL_NO_EXISTE };
  const cuerpo = e.error as { mensaje?: unknown } | null;
  const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
  return {
    estado: e.status,
    codigo,
    mensaje: e.status === 422 && servidor ? servidor : MENSAJE_SERVIDOR,
  };
}
