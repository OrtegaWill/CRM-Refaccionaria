import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import type { Factor, FactorNuevo } from './factores.tipos';
import { codigoDelError } from './portal.interceptor';
import {
  MENSAJES_FACTORES,
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
  mensajeDeEspera,
} from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { SesionDelPortal, URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Mis factores (IT-915; contrato de IT-805): listar, agregar, confirmar y quitar, todas con sesión reciente (el interceptor
 * repite el segundo factor; si se cancela llega `portal.sesion.confirmar`). Nunca lanza, sin `Idempotency-Key`. El secreto
 * que devuelve `agregar` pasa al llamador y aquí no se guarda.
 */
@Injectable({ providedIn: 'root' })
export class FactoresServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);
  private readonly sesion = inject(SesionDelPortal);

  listar(): Promise<ResultadoDelPortal<readonly Factor[]>> {
    return this.llamar(this.http.get<Factor[]>(`${this.base}/yo/factores`));
  }

  agregar(nombre: string): Promise<ResultadoDelPortal<FactorNuevo>> {
    return this.llamar(this.http.post<FactorNuevo>(`${this.base}/yo/factores`, { nombre }));
  }

  confirmar(id: string, codigo: string): Promise<ResultadoDelPortal<Factor>> {
    return this.llamar(
      this.http.post<Factor>(`${this.base}/yo/factores/${encodeURIComponent(id)}/confirmar`, {
        codigo,
      }),
    );
  }

  async quitar(id: string): Promise<ResultadoDelPortal<null>> {
    const r = await this.llamar(
      this.http.delete<void>(`${this.base}/yo/factores/${encodeURIComponent(id)}`),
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
    const cuerpo = e.error as { mensaje?: unknown; detalle?: unknown } | null;
    const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
    const campos: Record<string, string> = {};
    if (Array.isArray(cuerpo?.detalle))
      for (const d of cuerpo.detalle as { campo?: unknown; mensaje?: unknown }[])
        if (typeof d.campo === 'string' && typeof d.mensaje === 'string' && !campos[d.campo])
          campos[d.campo] = d.mensaje;
    const conocido = codigo
      ? (MENSAJES_FACTORES[codigo] ?? MENSAJES_ORGANIZACION[codigo] ?? MENSAJES_PORTAL[codigo])
      : undefined;
    return {
      estado: e.status,
      codigo,
      mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR,
      ...(Object.keys(campos).length ? { campos } : {}),
    };
  }
}
