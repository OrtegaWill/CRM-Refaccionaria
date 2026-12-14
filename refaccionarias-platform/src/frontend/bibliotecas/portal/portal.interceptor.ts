import { HttpErrorResponse, HttpEvent, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable, catchError, from, switchMap, throwError } from 'rxjs';
import {
  CODIGO_MARCA_NO_VALIDA,
  CODIGO_SEGUNDO_FACTOR_REQUERIDO,
  CODIGO_SESION_CONFIRMAR,
  CODIGO_SESION_REQUERIDA,
} from './portal.mensajes';
import {
  ENCABEZADO_MARCA,
  RELOJ_DEL_PORTAL,
  SesionDelPortal,
  URL_DEL_PORTAL,
} from './sesion-del-portal';

/** El código del cuerpo de error del servidor (`CuerpoDeError.codigo`). */
export function codigoDelError(e: HttpErrorResponse): string | undefined {
  const cuerpo = e.error as { codigo?: unknown } | null;
  return typeof cuerpo?.codigo === 'string' ? cuerpo.codigo : undefined;
}

/** `Retry-After` en segundos (entero o fecha HTTP). Sin valor legible, un segundo. */
export function segundosDeRetryAfter(valor: string | null, ahoraMs: number): number {
  if (valor === null) return 1;
  const texto = valor.trim();
  if (/^\d+$/.test(texto)) return Math.max(1, Number(texto));
  const fecha = Date.parse(texto);
  return Number.isNaN(fecha) ? 1 : Math.max(1, Math.ceil((fecha - ahoraMs) / 1000));
}

const esDelPortal = (url: string, base: string) => url === base || url.startsWith(`${base}/`);
const esEscritura = (r: HttpRequest<unknown>) => r.method !== 'GET' && r.method !== 'HEAD';

/**
 * Interceptor del portal (SPEC-SYN-003 §8.2 y §8.3). Solo toca `/api/v1/portal`: a otro destino jamás le manda la marca.
 * - Toda escritura lleva `X-Marca-Portal` si hay marca; las lecturas no la llevan.
 * - 401 `portal.sesion.requerida` o 403 `portal.marca.no_valida`: la sesión se pierde y se vuelve a entrar.
 * - 403 `portal.segundo_factor.requerido`: la sesión baja a «solo contraseña».
 * - 403 `portal.sesion.confirmar`: **no** es sesión perdida. Se pide repetir el segundo factor y, solo si se confirma,
 *   se reintenta una vez con la marca nueva. Si se cancela, el error llega a quien llamó.
 * - 429: se registra la espera de `Retry-After`.
 */
export const interceptorDelPortal: HttpInterceptorFn = (req, siguiente) => {
  const base = inject(URL_DEL_PORTAL);
  if (!esDelPortal(req.url, base)) return siguiente(req);
  const sesion = inject(SesionDelPortal);
  const reloj = inject(RELOJ_DEL_PORTAL);

  const enviar = (r: HttpRequest<unknown>, reintento: boolean): Observable<HttpEvent<unknown>> => {
    const marca = sesion.marca();
    const preparada = r.clone({
      withCredentials: true,
      ...(esEscritura(r) && marca ? { setHeaders: { [ENCABEZADO_MARCA]: marca } } : {}),
    });
    return siguiente(preparada).pipe(
      catchError((e: unknown) => {
        if (!(e instanceof HttpErrorResponse)) return throwError(() => e);
        const codigo = codigoDelError(e);
        if (e.status === 429) {
          sesion.esperar(segundosDeRetryAfter(e.headers.get('Retry-After'), reloj()));
        } else if (e.status === 401 && codigo === CODIGO_SESION_REQUERIDA) {
          sesion.perder('requerida');
        } else if (e.status === 403 && codigo === CODIGO_MARCA_NO_VALIDA) {
          sesion.perder('marca');
        } else if (e.status === 403 && codigo === CODIGO_SEGUNDO_FACTOR_REQUERIDO) {
          sesion.faltaSegundoFactor();
        } else if (e.status === 403 && codigo === CODIGO_SESION_CONFIRMAR && !reintento) {
          return from(sesion.pedirConfirmacion()).pipe(
            switchMap((confirmada) => (confirmada ? enviar(r, true) : throwError(() => e))),
          );
        }
        return throwError(() => e);
      }),
    );
  };
  return enviar(req, false);
};
