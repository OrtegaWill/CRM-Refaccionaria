import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { FiltroDeExistencias, PaginaDeExistencias } from './existencias.tipos';
import { codigoDelError } from './portal.interceptor';
import { MENSAJE_SERVIDOR, MENSAJE_SIN_RED } from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Existencia en red del portal (IT-744): una petición, nunca lanza. Alcance, permiso y cantidad los aplica el servidor;
 * un filtro vacío no se envía. No lee `Idempotency-Key`.
 */
@Injectable({ providedIn: 'root' })
export class ExistenciasServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  async buscar(filtro: FiltroDeExistencias): Promise<ResultadoDelPortal<PaginaDeExistencias>> {
    try {
      const valor = await firstValueFrom(
        this.http.get<PaginaDeExistencias>(`${this.base}/existencias?${consulta(filtro)}`),
      );
      return { ok: true, valor };
    } catch (e) {
      return { ok: false, error: traducir(e) };
    }
  }
}

/** Se arma a mano: `HttpParams` deja pasar `+` y `;` sin codificar. */
function consulta(f: FiltroDeExistencias): string {
  const pares: [string, string | number | undefined][] = [
    ['q', f.q],
    ['empresaId', f.empresaId],
    ['sucursalId', f.sucursalId],
    ['pagina', f.pagina],
    ['tamano', f.tamano],
  ];
  return pares
    .filter(([, v]) => v !== undefined && v !== '')
    .map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`)
    .join('&');
}

/** Decide por el `codigo` del cuerpo; los campos del 422 (`detalle: [{ campo, mensaje }]`) van a su campo. */
function traducir(e: unknown): ErrorDelPortal {
  if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
  if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
  const cuerpo = e.error as { mensaje?: unknown; detalle?: unknown } | null;
  const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
  const campos: Record<string, string> = {};
  if (Array.isArray(cuerpo?.detalle))
    for (const d of cuerpo.detalle as { campo?: unknown; mensaje?: unknown }[])
      if (typeof d.campo === 'string' && typeof d.mensaje === 'string' && !campos[d.campo])
        campos[d.campo] = d.mensaje;
  return {
    estado: e.status,
    codigo: codigoDelError(e),
    mensaje: servidor ?? MENSAJE_SERVIDOR,
    ...(Object.keys(campos).length ? { campos } : {}),
  };
}
