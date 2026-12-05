import type { HttpClient } from '@angular/common/http';
import { CODIGO_CUERPO_DISTINTO } from '../idempotencia/idempotencia';
import { conClave, llamarApi } from './llamar-api';
import type { ResultadoApi } from './llamar-api';

/**
 * Sonda de la clave (H8, opción B1 de `docs/borradores/diseno-h8-plazo.md`, DEC-214; comprobada en el servidor por IT-251).
 *
 * Una consulta por identificador que da 404 no dice por sí sola que la operación no se registró: el servidor pudo seguir
 * trabajando después de que el cliente dejó de esperar (plazo vencido, recarga, red caída). La sonda manda **la misma ruta, la
 * misma clave y la misma persona, sin cuerpo**. La clave se reserva dentro de la transacción de la operación, así que la sonda
 * espera a que el original termine y cierra la clave:
 * - 400 `core.peticion_mal_formada`: la clave no tenía respuesta y ya quedó tomada; el envío original ya no puede confirmarse.
 *   «No registrado», definitivo.
 * - 422 `core.idempotencia.cuerpo_distinto`: la clave ya tenía respuesta; se consulta otra vez (200 sí, 404 no).
 * - Cualquier otra cosa (409, 428, 401, 403, 5xx, sin red, vencido, 2xx): desconocido; no se borra nada y se puede volver a
 *   sondear.
 *
 * Reglas: R1 ningún 404 es «no» por sí solo cuando hay sonda; R2 no se sondea con el envío en el aire en la pestaña (ni con la
 * entrada en otra pestaña viva, ni esperando una autorización: eso también es estar en el aire); R3 tras un «no» se descarta el
 * envío congelado; R4 primero se consulta y luego se sondea; R5 la ruta sale de los datos de la entrada. C2: la clave dura
 * 24 h; pasadas, no se sondea y manda la consulta.
 */

/** Lo que dice el servidor a la sonda. */
export type LecturaDeSonda = 'no' | 'ya-tenia' | 'desconocido';
export type Existencia = 'si' | 'no' | 'desconocido';

export const CODIGO_PETICION_MAL_FORMADA = 'core.peticion_mal_formada';
/** Vigencia de una clave de idempotencia en el servidor (SPEC-CORE-002 §5.1). Es técnica, no de negocio. */
export const VIGENCIA_DE_LA_CLAVE_MS = 24 * 3_600_000;

/** Solo el 400 de petición mal formada y el 422 de cuerpo distinto dicen algo; lo demás es «desconocido» (C1). */
export function leerSonda(r: ResultadoApi<unknown>): LecturaDeSonda {
  if (r.ok || r.error.clase !== 'regla') return 'desconocido';
  if (r.error.codigo === CODIGO_PETICION_MAL_FORMADA) return 'no';
  if (r.error.codigo === CODIGO_CUERPO_DISTINTO) return 'ya-tenia';
  return 'desconocido';
}

/** Las rutas que admiten sonda (R5): una por operación, con los identificadores de la entrada del diario. */
export type RutaDeSonda =
  | { readonly tipo: 'venta' }
  | { readonly tipo: 'documento' }
  | { readonly tipo: 'cobro' }
  | { readonly tipo: 'movimiento'; readonly turnoId: string }
  | { readonly tipo: 'reembolso' }
  | { readonly tipo: 'cancelacion'; readonly documentoId: string }
  | { readonly tipo: 'devolucion' }
  | { readonly tipo: 'aplicar-anticipo'; readonly anticipoId: string }
  | { readonly tipo: 'devolver-anticipo'; readonly anticipoId: string };

const seg = encodeURIComponent;

/** La ruta, relativa a la URL de la API, a la que salió el envío original (C4: otra ruta da un «no» falso). */
export function rutaDeSonda(r: RutaDeSonda): string {
  switch (r.tipo) {
    case 'venta':
      return '/pos/ventas';
    case 'documento':
      return '/ven/documentos';
    case 'cobro':
      return '/pos/cobros';
    case 'movimiento':
      return `/pos/turnos/${seg(r.turnoId)}/movimientos`;
    case 'reembolso':
      return '/pos/reembolsos';
    case 'cancelacion':
      return `/ven/documentos/${seg(r.documentoId)}/cancelar`;
    case 'devolucion':
      return '/ven/devoluciones';
    case 'aplicar-anticipo':
      return `/ven/anticipos/${seg(r.anticipoId)}/aplicar`;
    case 'devolver-anticipo':
      return `/ven/anticipos/${seg(r.anticipoId)}/devolver`;
  }
}

/** La sonda: la misma ruta y la misma clave, sin cuerpo. La persona es la de la sesión (C4: la entrada es suya). */
export function sondarClave(
  http: HttpClient,
  urlApi: string,
  ruta: RutaDeSonda,
  clave: string,
): Promise<ResultadoApi<unknown>> {
  return llamarApi(http.post<unknown>(`${urlApi}${rutaDeSonda(ruta)}`, null, conClave(clave)));
}

/** La clave con la que salió el envío y cuándo salió por última vez (o el latido de su entrada, que nunca es anterior). */
export interface ClaveEnviada {
  readonly clave: string;
  readonly desde: number;
}

export interface ConsultaConSonda<T> {
  /** La consulta por identificador: 200 sí, 404 no se encontró (todavía). */
  readonly consulta: () => Promise<ResultadoApi<T>>;
  /** La sonda con la clave del envío; `null` si esta operación no admite sonda (compras, inventarios: siguen como antes). */
  readonly sonda: ((clave: string) => Promise<ResultadoApi<unknown>>) | null;
  readonly clave: ClaveEnviada | null;
  /** ¿Hay un envío de esta operación en el aire en esta pestaña? (R2). Se pregunta antes y después de cada paso. */
  readonly enElAire: () => boolean;
  /** `false` si se descartó a media consulta: no se sigue preguntando. */
  readonly vigente?: () => boolean;
  readonly ahora?: () => number;
}

export interface ResultadoDeConsulta<T> {
  readonly existe: Existencia;
  /** La última respuesta de la consulta por identificador (la de 200 si existe). */
  readonly r: ResultadoApi<T>;
  /** El «no» lo dio la sonda (o la clave vencida): el envío congelado ya no puede confirmarse y se descarta (R3). */
  readonly cerrada: boolean;
}

/**
 * Consulta y, ante un 404, sondea (R4). Sin sonda, el 404 es «no» como siempre, salvo con el envío en el aire. `null`: se
 * descartó mientras se preguntaba.
 */
export async function consultarConSonda<T>(
  o: ConsultaConSonda<T>,
): Promise<ResultadoDeConsulta<T> | null> {
  const vigente = o.vigente ?? (() => true);
  const volaba = o.enElAire();
  const r = await o.consulta();
  if (!vigente()) return null;
  const desconocido = { existe: 'desconocido' as const, r, cerrada: false };
  if (r.ok) return { existe: 'si', r, cerrada: false };
  if (r.error.clase !== 'no-existe' || volaba || o.enElAire()) return desconocido;
  if (!o.sonda) return { existe: 'no', r, cerrada: false };
  // Sin la clave no hay sonda posible: el 404 solo no basta (R1).
  if (!o.clave) return desconocido;
  // C2: pasadas las 24 h la clave ya no existe en el servidor y el original terminó hace mucho: manda la consulta.
  const ahora = (o.ahora ?? Date.now)();
  if (ahora - o.clave.desde >= VIGENCIA_DE_LA_CLAVE_MS) return { existe: 'no', r, cerrada: true };
  const s = leerSonda(await o.sonda(o.clave.clave));
  if (!vigente()) return null;
  if (s === 'no') return { existe: 'no', r, cerrada: true };
  if (s === 'desconocido') return desconocido;
  // La clave ya tenía respuesta: lo que diga la consulta ahora es definitivo.
  const r2 = await o.consulta();
  if (!vigente()) return null;
  if (r2.ok) return { existe: 'si', r: r2, cerrada: false };
  return r2.error.clase === 'no-existe'
    ? { existe: 'no', r: r2, cerrada: true }
    : { existe: 'desconocido', r: r2, cerrada: false };
}
