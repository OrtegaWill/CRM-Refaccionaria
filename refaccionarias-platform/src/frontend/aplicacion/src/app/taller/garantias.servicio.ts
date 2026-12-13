import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ResultadoApi, llamarApi } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { Observable, catchError, from, switchMap, throwError } from 'rxjs';
import { MENSAJES_ENTREGA } from './entrega.mensajes';
import type { PaginaDeGarantias } from './garantias.tipos';

export const TAMANO_DE_GARANTIAS = 100;

/** Con `responseType: 'blob'` el cuerpo de un rechazo también es un `Blob`: se convierte a su JSON. */
function errorLegible(e: unknown): Observable<never> {
  if (!(e instanceof HttpErrorResponse && e.error instanceof Blob)) return throwError(() => e);
  return from(e.error.text()).pipe(
    switchMap((t) => {
      let cuerpo: unknown = null;
      try {
        cuerpo = JSON.parse(t);
      } catch {
        cuerpo = null;
      }
      return throwError(
        () => new HttpErrorResponse({ error: cuerpo, status: e.status, url: e.url ?? undefined }),
      );
    }),
  );
}

/** Garantías de una unidad y comprobante de entrega (SPEC-TAL-004 §6.1 puntos 8 y 10). Solo lectura. */
@Injectable({ providedIn: 'root' })
export class GarantiasServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  activas(unidadId: string): Promise<ResultadoApi<PaginaDeGarantias>> {
    return llamarApi(
      this.http.get<PaginaDeGarantias>(`${this.entorno.urlApi}/tal/garantias`, {
        params: { unidadId, activas: true, pagina: 1, tamano: TAMANO_DE_GARANTIAS },
      }),
      MENSAJES_ENTREGA,
    );
  }

  /** Un rechazo de regla enseña el mensaje del servidor; una falla suya o de red, el genérico. */
  async comprobante(ordenId: string): Promise<ResultadoApi<Blob>> {
    const r = await llamarApi(
      this.http
        .get(`${this.entorno.urlApi}/tal/ordenes/${encodeURIComponent(ordenId)}/entrega/pdf`, {
          responseType: 'blob',
        })
        .pipe(catchError(errorLegible)),
      MENSAJES_ENTREGA,
    );
    if (r.ok || !['regla', 'conflicto', 'no-existe'].includes(r.error.clase)) return r;
    const mensaje = r.error.cuerpo?.['mensaje'];
    return typeof mensaje === 'string' && mensaje
      ? { ok: false, error: { ...r.error, mensaje } }
      : r;
  }
}
