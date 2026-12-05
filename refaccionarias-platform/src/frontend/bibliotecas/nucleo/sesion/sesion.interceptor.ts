import {
  HttpContextToken,
  HttpErrorResponse,
  HttpEvent,
  HttpHandlerFn,
  HttpInterceptorFn,
  HttpRequest,
} from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable, catchError, from, switchMap, throwError } from 'rxjs';
import { NotificacionServicio } from '@ui/notificacion/notificacion.servicio';
import { ConexionServicio } from '../conexion/conexion.servicio';
import { ENTORNO } from '../configuracion/entorno';
import { DispositivoServicio, motivoDeError } from '../dispositivo/dispositivo.servicio';
import { CREDENCIALES_DE_TERCERO } from './credenciales-de-tercero';
import {
  CODIGO_MODULO_NO_ADMITIDO,
  MENSAJE_MODULO_NO_ADMITIDO,
  MENSAJE_SIN_PERMISO,
} from './mensajes';
import {
  CODIGO_DEBE_CAMBIAR_CONTRASENA,
  CODIGO_TERMINAL_NO_AUTORIZADA,
  SesionServicio,
  codigoDeError,
  esRutaDeDispositivo,
  esRutaDeSesion,
  esRutaDeVerificacion,
} from './sesion.servicio';

const CODIGO_CREDENCIALES_NO_VALIDAS = 'core.sesion.credenciales_o_acceso_no_validos';

/** Marca la petición que ya se reintentó tras renovar: nunca se reintenta dos veces. */
const REINTENTADA = new HttpContextToken<boolean>(() => false);

function idDeCorrelacion(): string {
  return (
    globalThis.crypto?.randomUUID?.() ??
    `c-${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`
  );
}

/**
 * Interceptor de la API (IT-012). Solo toca las peticiones a `urlApi`: a otro destino jamás
 * se le manda el token.
 * - Agrega `X-Correlacion` (si no lo trae), `X-Dispositivo` (el `dispositivoId` de la PC con la bandera
 *   `pcConParDeClaves`; si no, el token de terminal del entorno, si lo tiene)
 *   y `Authorization: Bearer` (salvo en iniciar y renovar sesión, o si la petición ya lo trae).
 * - 401 fuera de las rutas de sesión: renueva una sola vez y reintenta una sola vez; si la
 *   renovación se rechaza, la sesión se cierra y la aplicación muestra el inicio de sesión. Si entre el envío y la
 *   respuesta la sesión se cerró o se revocó, la petición no se renueva ni se repite (DEC-088 a).
 * - 403 de terminal no autorizada: la sesión pasa a `terminal-no-autorizada` sin descartar lo capturado
 *   (DEC-090); 403 `debe_cambiar_contrasena`: abre la pantalla de cambio, sin aviso; otro 403 es falta de permiso y se avisa.
 */
export const interceptorSesion: HttpInterceptorFn = (req, siguiente) => {
  const entorno = inject(ENTORNO);
  if (req.url !== entorno.urlApi && !req.url.startsWith(`${entorno.urlApi}/`))
    return siguiente(req);

  const sesion = inject(SesionServicio);
  const conexion = inject(ConexionServicio);
  const notificaciones = inject(NotificacionServicio);
  const dispositivo = inject(DispositivoServicio);
  const generacion = sesion.generacion();
  const deOtraSesion = (): boolean => sesion.generacion() !== generacion;

  const preparar = (r: HttpRequest<unknown>): HttpRequest<unknown> => {
    const cabeceras: Record<string, string> = {};
    if (!r.headers.has('X-Correlacion')) cabeceras['X-Correlacion'] = idDeCorrelacion();
    if (dispositivo.habilitado) {
      const id = dispositivo.dispositivoId();
      if (id) cabeceras['X-Dispositivo'] = id;
    } else if (entorno.tokenTerminal) cabeceras['X-Dispositivo'] = entorno.tokenTerminal;
    const acceso = sesion.tokenDeAcceso();
    const sinToken =
      esRutaDeSesion(r.url, entorno.urlApi) || esRutaDeDispositivo(r.url, entorno.urlApi);
    if (acceso && !r.headers.has('Authorization') && !sinToken) {
      cabeceras['Authorization'] = `Bearer ${acceso}`;
    }
    return r.clone({ setHeaders: cabeceras });
  };

  const enviar = (r: HttpRequest<unknown>, next: HttpHandlerFn): Observable<HttpEvent<unknown>> => {
    const preparada = preparar(r);
    const tokenUsado = preparada.headers.get('Authorization')?.replace(/^Bearer /, '');
    return next(preparada).pipe(
      catchError((e: unknown) => {
        if (!(e instanceof HttpErrorResponse)) return throwError(() => e);
        if (e.status === 0 && !r.url.endsWith('/core/salud')) conexion.reportarFallaDeRed();
        const propia =
          esRutaDeSesion(r.url, entorno.urlApi) ||
          esRutaDeDispositivo(r.url, entorno.urlApi) ||
          (r.method === 'DELETE' && r.url.endsWith('/core/sesiones'));
        // Un 401 de `verificar` es una contraseña mala: renovar y reintentar contaría dos intentos (IT-015).
        // Lo mismo con las credenciales de un autorizador (IT-020): la sesión del solicitante no se toca.
        const credencialesDeTercero =
          r.context.get(CREDENCIALES_DE_TERCERO) &&
          codigoDeError(e) === CODIGO_CREDENCIALES_NO_VALIDAS;
        if (
          e.status === 401 &&
          !propia &&
          !credencialesDeTercero &&
          !esRutaDeVerificacion(r.url, entorno.urlApi) &&
          tokenUsado !== undefined &&
          // Un 401 tardío de la sesión anterior no se reenvía con la nueva ni la vence.
          !deOtraSesion()
        ) {
          if (r.context.get(REINTENTADA)) {
            sesion.vencer();
            return throwError(() => e);
          }
          return from(sesion.renovar(tokenUsado)).pipe(
            switchMap((resultado) => {
              if (resultado !== 'renovada' || deOtraSesion()) return throwError(() => e);
              r.context.set(REINTENTADA, true);
              return enviar(r, next);
            }),
          );
        }
        if (e.status === 403 && !propia) {
          if (codigoDeError(e) === CODIGO_TERMINAL_NO_AUTORIZADA)
            sesion.revocarTerminal(motivoDeError(e));
          else if (codigoDeError(e) === CODIGO_DEBE_CAMBIAR_CONTRASENA)
            sesion.exigirCambioDeContrasena();
          else if (codigoDeError(e) === CODIGO_MODULO_NO_ADMITIDO)
            notificaciones.mostrar(MENSAJE_MODULO_NO_ADMITIDO);
          else notificaciones.mostrar(MENSAJE_SIN_PERMISO);
        }
        return throwError(() => e);
      }),
    );
  };
  return enviar(req, siguiente);
};
