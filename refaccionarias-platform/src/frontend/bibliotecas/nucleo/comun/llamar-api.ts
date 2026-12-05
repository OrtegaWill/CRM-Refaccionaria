import { HttpClient, HttpErrorResponse, HttpHandler, HttpParams } from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { ErrorUi, errorUi } from '../administracion/administracion.errores';
import type { Pagina } from '../administracion/administracion.tipos';
import { CABECERA_IDEMPOTENCIA } from '../idempotencia/idempotencia';

/**
 * Un error de la API con el cuerpo que mandó el servidor (IT-024): TER y CAT responden con datos que la
 * pantalla necesita para decidir (las coincidencias de un duplicado, el existente de un identificador
 * repetido, las advertencias). `errorUi` los descarta a propósito; aquí se conservan en `cuerpo`.
 */
export interface ErrorDeApi extends ErrorUi {
  readonly cuerpo?: Readonly<Record<string, unknown>>;
}

export type ResultadoApi<T> =
  { readonly ok: true; readonly valor: T } | { readonly ok: false; readonly error: ErrorDeApi };

/** Plazo de las peticiones de caja y venta (IT-244, H8). */
export const ESPERA_CAJA_Y_VENTA_MS = 30_000;
export const MENSAJE_SIN_CONTESTACION =
  'El servidor de la sucursal no contestó a tiempo. No sabemos si la operación quedó registrada: repite el mismo envío hasta que el servidor conteste. No la captures de nuevo.';
/**
 * Código propio del cliente para un plazo vencido (IT-244, ciclo 2). El servidor pudo seguir trabajando: tras él, un 404 en
 * la consulta por identificador **no** dice «no registrado». Solo lo resuelve una respuesta del servidor al mismo envío.
 */
export const CODIGO_PLAZO_VENCIDO = 'cliente.plazo_vencido';
/** Lo que se dice cuando, tras un vencimiento, la consulta todavía no encuentra la operación. */
export const MENSAJE_VENCIDO_SIN_ENCONTRAR =
  'El servidor no contestó a tiempo y la consulta todavía no encuentra la operación: eso no quiere decir que no se registró. Repite el mismo envío (mismos datos) hasta que el servidor conteste. No la captures de nuevo ni la canceles.';

/** ¿Este resultado es un plazo vencido (y no una respuesta del servidor)? */
export const esVencimiento = (r: {
  readonly ok: boolean;
  readonly error?: { readonly codigo?: string };
}): boolean => !r.ok && r.error?.codigo === CODIGO_PLAZO_VENCIDO;

/**
 * Un `HttpClient` cuyas peticiones llevan plazo (solo lo usan los servicios de caja y venta). El plazo va **en cada
 * petición**, no sobre toda la llamada: mientras alguien teclea una autorización (428) no corre, y el reenvío tiene el suyo.
 * Debe llamarse en un contexto de inyección.
 */
export function httpConPlazo(ms: number = ESPERA_CAJA_Y_VENTA_MS): HttpClient {
  const canal = inject(HttpHandler);
  return new HttpClient({ handle: (r) => canal.handle(r.clone({ timeout: ms })) });
}

/** El plazo venció: no dice nada de lo que hizo el servidor, aunque ya hubiera llegado un estado. */
const vencio = (e: unknown) =>
  e instanceof HttpErrorResponse && (e.error as { name?: unknown } | null)?.name === 'TimeoutError';

/** Hace una petición y devuelve el valor o el error ya traducido; nunca lanza. */
export async function llamarApi<T>(
  peticion: Observable<T>,
  mensajes: Readonly<Record<string, string>> = {},
): Promise<ResultadoApi<T>> {
  try {
    return { ok: true, valor: await firstValueFrom(peticion) };
  } catch (e) {
    if (vencio(e)) {
      return {
        ok: false,
        error: {
          clase: 'sin-red',
          codigo: CODIGO_PLAZO_VENCIDO,
          mensaje: MENSAJE_SIN_CONTESTACION,
          recargar: false,
        },
      };
    }
    const base = errorUi(e);
    const cuerpo =
      e instanceof HttpErrorResponse && typeof e.error === 'object' && e.error !== null
        ? (e.error as Record<string, unknown>)
        : undefined;
    // Un 422 o 409 con un código del módulo se explica con el texto del módulo.
    const propio =
      (base.clase === 'regla' || base.clase === 'conflicto') && base.codigo
        ? mensajes[base.codigo]
        : undefined;
    return { ok: false, error: { ...base, ...(propio ? { mensaje: propio } : {}), cuerpo } };
  }
}

/** Encabezado de idempotencia de una escritura. */
export const conClave = (clave: string) => ({ headers: { [CABECERA_IDEMPOTENCIA]: clave } });

export interface Paginacion {
  readonly pagina: number;
  readonly tamano: number;
}

/** Parámetros de lista: pagina y tamano, más los filtros que traen valor. */
export function parametros(
  p: Paginacion,
  filtros: Readonly<Record<string, string | number | boolean | null | undefined>> = {},
): HttpParams {
  let params = new HttpParams().set('pagina', p.pagina).set('tamano', p.tamano);
  for (const [k, v] of Object.entries(filtros)) {
    if (v !== undefined && v !== null && v !== '') params = params.set(k, v);
  }
  return params;
}

export type { Pagina };
