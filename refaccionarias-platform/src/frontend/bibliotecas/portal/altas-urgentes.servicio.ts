import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import type {
  AltaUrgente,
  ConceptoResuelto,
  CuerpoDeAdopcion,
  CuerpoDeUnion,
  FiltroDeAltas,
  PaginaDeAltas,
} from './altas-urgentes.tipos';
import { codigoDelError } from './portal.interceptor';
import {
  MENSAJES_DE_ALTAS,
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
} from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Altas urgentes del portal, lectura, adoptar y unir (SPEC-SYN-003 §6 fila «Altas urgentes»; IT-687, IT-815): una petición por método, nunca
 * lanza. El alcance, el permiso y el costo los aplica el servidor; `empresaId`, `sucursalId` y `motivo` solo filtran y un
 * filtro vacío no se envía.
 */
@Injectable({ providedIn: 'root' })
export class AltasUrgentesServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  listar(filtro: FiltroDeAltas): Promise<ResultadoDelPortal<PaginaDeAltas>> {
    let params = new HttpParams();
    if (filtro.empresaId) params = params.set('empresaId', filtro.empresaId);
    if (filtro.sucursalId) params = params.set('sucursalId', filtro.sucursalId);
    if (filtro.motivo) params = params.set('motivo', filtro.motivo);
    params = params.set('pagina', filtro.pagina).set('tamano', filtro.tamano);
    return this.llamar(this.http.get<PaginaDeAltas>(`${this.base}/cat/altas-urgentes`, { params }));
  }

  una(id: string): Promise<ResultadoDelPortal<AltaUrgente>> {
    return this.llamar(
      this.http.get<AltaUrgente>(`${this.base}/cat/altas-urgentes/${encodeURIComponent(id)}`),
    );
  }

  /** IT-802: sin `Idempotency-Key` (la máquina de estados responde 409 a la repetición). */
  adoptar(id: string, cuerpo: CuerpoDeAdopcion): Promise<ResultadoDelPortal<ConceptoResuelto>> {
    return this.llamar(
      this.http.post<ConceptoResuelto>(
        `${this.base}/cat/altas-urgentes/${encodeURIComponent(id)}/adoptar`,
        cuerpo,
      ),
    );
  }

  unir(id: string, cuerpo: CuerpoDeUnion): Promise<ResultadoDelPortal<ConceptoResuelto>> {
    return this.llamar(
      this.http.post<ConceptoResuelto>(
        `${this.base}/cat/altas-urgentes/${encodeURIComponent(id)}/unir`,
        cuerpo,
      ),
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
    ? (MENSAJES_DE_ALTAS[codigo] ?? MENSAJES_ORGANIZACION[codigo] ?? MENSAJES_PORTAL[codigo])
    : undefined;
  return { estado: e.status, codigo, mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR };
}
