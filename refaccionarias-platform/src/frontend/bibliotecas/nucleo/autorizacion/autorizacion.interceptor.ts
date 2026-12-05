import {
  HttpErrorResponse,
  HttpEventType,
  HttpEvent,
  HttpHandlerFn,
  HttpInterceptorFn,
  HttpRequest,
} from '@angular/common/http';
import { InjectionToken, inject } from '@angular/core';
import { Observable, catchError, from, switchMap, tap, throwError } from 'rxjs';
import { NotificacionServicio } from '@ui/notificacion/notificacion.servicio';
import { ENTORNO } from '../configuracion/entorno';
import { CABECERA_IDEMPOTENCIA, claveNueva } from '../idempotencia/idempotencia';
import { AutorizacionesRecordadas } from './autorizaciones-recordadas';
import type { PresentadorDeAutorizacion, SolicitudDeAutorizacion } from './autorizacion.tipos';

/** La aplicación registra aquí el diálogo (con carga diferida): este archivo va en el paquete inicial y no lo importa. */
export const PRESENTADOR_DE_AUTORIZACION = new InjectionToken<PresentadorDeAutorizacion>(
  'PRESENTADOR_DE_AUTORIZACION',
);

export const CODIGO_AUTORIZACION_NO_VALIDA = 'core.autorizacion.no_valida';
export const MENSAJE_SOLICITUD_PENDIENTE =
  'La solicitud quedó pendiente. Cuando otra persona la autorice, vuelve a guardar con los mismos datos y la operación termina.';
/** Tope de autorizaciones seguidas de una misma operación: una por cada tipo de excepción de la venta (DEC-137: descuento, precio, margen, crédito y sin existencia); evita un ciclo si el servidor sigue pidiendo. */
export const MAXIMO_DE_RONDAS = 5;

/** Los pasos de aprobar y rechazar jamás se reenvían ni piden autorización (no pueden formar un ciclo). */
const RUTA_DE_RESOLUCION = /\/core\/autorizaciones\/[^/]+\/(aprobar|rechazar)(?:\?|$)/;

function esSolicitud(cuerpo: unknown): cuerpo is SolicitudDeAutorizacion {
  const c = cuerpo as Partial<SolicitudDeAutorizacion> | null;
  return (
    typeof c === 'object' &&
    c !== null &&
    c.tipo === 'requiere-autorizacion' &&
    typeof c.solicitudId === 'string' &&
    typeof c.accion === 'string'
  );
}

const sinCuerpo = (r: HttpRequest<unknown>) => r.body === null || r.body === undefined;

/**
 * El método con el que se recuerda una autorización: distingue la operación que salió con cuerpo de la que salió sin él. Así una
 * petición sin cuerpo con la clave de una operación con cuerpo se reconoce como su sonda (IT-332).
 */
const metodoRecordado = (r: HttpRequest<unknown>) =>
  sinCuerpo(r) ? `${r.method} sin-cuerpo` : r.method;

/** La misma petición con `autorizacionId` en su cuerpo y la misma `Idempotency-Key` (o una, si no traía). */
export function conAutorizacion(
  r: HttpRequest<unknown>,
  autorizacionId: string,
): HttpRequest<unknown> {
  const base = r.headers.has(CABECERA_IDEMPOTENCIA)
    ? r
    : r.clone({ setHeaders: { [CABECERA_IDEMPOTENCIA]: claveNueva() } });
  const cuerpo = r.body;
  if (typeof FormData !== 'undefined' && cuerpo instanceof FormData) {
    const copia = new FormData();
    cuerpo.forEach((v, k) => copia.append(k, v));
    copia.set('autorizacionId', autorizacionId);
    return base.clone({ body: copia });
  }
  if (cuerpo === null || cuerpo === undefined) return base.clone({ body: { autorizacionId } });
  if (typeof cuerpo === 'object' && !Array.isArray(cuerpo))
    return base.clone({ body: { ...(cuerpo as object), autorizacionId } });
  return base;
}

/**
 * Interceptor del 428 `requiere-autorizacion` de cualquier módulo (IT-020, alcance 1; SPEC-CORE-002
 * §5.1 y §6.1). Con la bandera `core002` encendida:
 * - 428: abre el diálogo de autorización. Si la persona autoriza ahí, la operación original se
 *   reenvía sola con `autorizacionId` y **la misma** `Idempotency-Key`. Si espera o cancela, el 428
 *   original llega a quien llamó (la solicitud queda pendiente en la bandeja de otra persona).
 * - 422 `core.autorizacion.no_valida` en un reenvío: ofrece volver a pedir la autorización, con una `Idempotency-Key` nueva.
 * - Un 428 nuevo (venció y se puede volver a pedir) repite el diálogo, hasta {@link MAXIMO_DE_RONDAS}.
 * - La sonda de la clave (sin cuerpo) de una operación autorizada que quedó sin respuesta no se toca (IT-332).
 * Con la bandera apagada, o sin presentador registrado, no toca nada. Va por fuera del interceptor de
 * sesión para que el reenvío pase por él completo (renovación de token incluida).
 */
export const interceptorAutorizacion: HttpInterceptorFn = (req, siguiente) => {
  const entorno = inject(ENTORNO);
  if (entorno.banderas?.core002 !== true) return siguiente(req);
  if (req.url !== entorno.urlApi && !req.url.startsWith(`${entorno.urlApi}/`))
    return siguiente(req);
  if (RUTA_DE_RESOLUCION.test(req.url)) return siguiente(req);
  const presentador = inject(PRESENTADOR_DE_AUTORIZACION, { optional: true });
  if (!presentador) return siguiente(req);
  const notificaciones = inject(NotificacionServicio);
  const recordadas = inject(AutorizacionesRecordadas);

  const enviar = (
    r: HttpRequest<unknown>,
    original: HttpRequest<unknown>,
    ronda: number,
    next: HttpHandlerFn,
  ): Observable<HttpEvent<unknown>> =>
    next(r).pipe(
      tap((ev) => {
        // La operación terminó: la clave ya no necesita su autorización.
        if (ev.type === HttpEventType.Response) {
          const k = original.headers.get(CABECERA_IDEMPOTENCIA);
          if (k) recordadas.olvidar(k);
        }
      }),
      catchError((e: unknown) => {
        if (!(e instanceof HttpErrorResponse)) return throwError(() => e);
        if (e.status === 428 && esSolicitud(e.error) && ronda < MAXIMO_DE_RONDAS) {
          const solicitud = e.error;
          return from(presentador.abrirDialogo(solicitud)).pipe(
            switchMap((d) => {
              if (d.decision === 'autorizada') {
                const k = original.headers.get(CABECERA_IDEMPOTENCIA);
                if (k)
                  recordadas.recordar(k, metodoRecordado(original), original.url, d.autorizacionId);
                return enviar(
                  conAutorizacion(original, d.autorizacionId),
                  original,
                  ronda + 1,
                  next,
                );
              }
              if (d.decision === 'pendiente') notificaciones.mostrar(MENSAJE_SOLICITUD_PENDIENTE);
              return throwError(() => e);
            }),
          );
        }
        const codigo = (e.error as { codigo?: string } | null)?.codigo;
        if (
          e.status === 422 &&
          codigo === CODIGO_AUTORIZACION_NO_VALIDA &&
          r !== original &&
          ronda < MAXIMO_DE_RONDAS
        ) {
          // Una autorización que ya no vale (vencida o usada por otra persona) no se vuelve a adjuntar.
          const claveVieja = original.headers.get(CABECERA_IDEMPOTENCIA);
          if (claveVieja) recordadas.olvidar(claveVieja);
          return from(presentador.ofrecerVolverAPedir()).pipe(
            switchMap((otraVez) => {
              if (!otraVez) return throwError(() => e);
              // Una autorización nueva es una operación nueva: lleva su propia clave de idempotencia.
              const nueva = original.clone({
                setHeaders: { [CABECERA_IDEMPOTENCIA]: claveNueva() },
              });
              return enviar(nueva, nueva, ronda + 1, next);
            }),
          );
        }
        return throwError(() => e);
      }),
    );
  const clave = req.headers.get(CABECERA_IDEMPOTENCIA);
  // La sonda de la clave (`sonda-de-clave.ts`) pregunta sin cuerpo por una operación que sí lo llevaba: sale intacta, sin
  // autorización, sin diálogo y sin tocar lo recordado, que sigue sirviendo al reenvío de verdad (IT-332; BR-CORE-004).
  if (clave && sinCuerpo(req) && recordadas.de(clave, req.method, req.url)) return siguiente(req);
  const yaAutorizada = clave ? recordadas.de(clave, metodoRecordado(req), req.url) : undefined;
  const inicial = yaAutorizada ? conAutorizacion(req, yaAutorizada) : req;
  // `original` es siempre la petición sin autorización: si la recordada ya no vale, se vuelve a pedir desde ahí.
  return enviar(inicial, req, 0, siguiente);
};
