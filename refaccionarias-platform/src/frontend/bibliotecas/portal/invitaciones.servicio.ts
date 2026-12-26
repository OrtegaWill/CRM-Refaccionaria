import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import type { FiltroDeInvitaciones, PaginaDeInvitaciones } from './invitaciones.tipos';
import { codigoDelError } from './portal.interceptor';
import {
  MENSAJES_INVITACIONES,
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
  mensajeDeEspera,
} from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { SesionDelPortal, URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Invitaciones de la organización (IT-915; contrato de IT-804): listar y cancelar. Una petición por método, nunca lanza. Sin
 * `Idempotency-Key`. El 403 `portal.sesion.confirmar` del `DELETE` lo resuelve el interceptor; si se cancela llega aquí.
 */
@Injectable({ providedIn: 'root' })
export class InvitacionesServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);
  private readonly sesion = inject(SesionDelPortal);

  listar(filtro: FiltroDeInvitaciones): Promise<ResultadoDelPortal<PaginaDeInvitaciones>> {
    const pares: [string, string | number | undefined][] = [
      ['estado', filtro.estado],
      ['pagina', filtro.pagina],
      ['tamano', filtro.tamano],
    ];
    const consulta = pares
      .filter(([, v]) => v !== undefined && v !== '')
      .map(([k, v]) => `${k}=${encodeURIComponent(String(v))}`)
      .join('&');
    return this.llamar(
      this.http.get<PaginaDeInvitaciones>(`${this.base}/invitaciones?${consulta}`),
    );
  }

  /** Pendiente → 204; ya vencida → 204; usada → 409 `portal.invitacion.usada`. */
  async cancelar(id: string): Promise<ResultadoDelPortal<null>> {
    const r = await this.llamar(
      this.http.delete<void>(`${this.base}/invitaciones/${encodeURIComponent(id)}`),
    );
    return r.ok ? { ok: true, valor: null } : r;
  }

  private async llamar<T>(peticion: Observable<T>): Promise<ResultadoDelPortal<T>> {
    try {
      return { ok: true, valor: await firstValueFrom(peticion) };
    } catch (e) {
      return { ok: false, error: this.traducir(e) };
    }
  }

  private traducir(e: unknown): ErrorDelPortal {
    if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
    if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
    const codigo = codigoDelError(e);
    if (e.status === 429)
      return {
        estado: 429,
        codigo,
        mensaje: mensajeDeEspera(Math.max(1, this.sesion.segundosDeEspera())),
      };
    const cuerpo = e.error as { mensaje?: unknown } | null;
    const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
    const conocido = codigo
      ? (MENSAJES_INVITACIONES[codigo] ?? MENSAJES_ORGANIZACION[codigo] ?? MENSAJES_PORTAL[codigo])
      : undefined;
    return { estado: e.status, codigo, mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR };
  }
}
