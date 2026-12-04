import { signal } from '@angular/core';
import { CODIGO_EN_PROCESO, claveNueva } from '../idempotencia/idempotencia';

/**
 * Envío sin respuesta (IT-030, revisión): cuando una escritura que mueve inventario no recibe una respuesta que diga si se
 * aplicó, NO se sabe si el servidor la aplicó. Repetirla con otra clave, o recalculada, podría contarla dos veces. Por eso
 * el envío se **congela** con su cuerpo, su versión y su clave exactos, hasta tener una respuesta definitiva:
 * - **Por confirmar** (no dice nada del envío original): red caída, tiempo agotado, 408, 429, cualquier 5xx (502, 503,
 *   504…) y el 409 `core.idempotencia.en_proceso` (el envío original SIGUE CORRIENDO con esa clave). Además, en un
 *   **reintento**, el 401 (`sesion` y `credenciales`) y el 403 (`permiso`): salen del canal antes de mirar la clave. En el
 *   primer envío esos mismos 401 y 403 sí son definitivos: es la respuesta directa a lo que se mandó.
 * - **Aplicado**: 2xx, también la respuesta guardada que devuelve el servidor para la misma clave.
 * - **No aplicado** (definitivo, llegan después de mirar la clave): 404, 409 (salvo `en_proceso`), 422 y 428. Quien lo
 *   envió recupera sus `datos`.
 * Mientras hay uno por confirmar, lo único que sale es ESE MISMO envío con la MISMA clave; nada lo recalcula ni lo edita.
 * El servidor responde con lo guardado a la misma clave y el mismo cuerpo aunque la versión del documento ya haya
 * cambiado (`IdempotenciaMiddleware` busca la clave antes de ejecutar nada), y una respuesta 5xx revierte la operación.
 * La respuesta que llega después de `descartar()` no se interpreta (IT-182): `enviar` y `reintentar` devuelven `null`.
 */

export interface ResultadoEnviable {
  readonly ok: boolean;
  readonly error?: { readonly clase: string; readonly codigo?: string };
}

export type DestinoDeEnvio = 'aplicado' | 'no-aplicado' | 'por-confirmar';

export interface EnvioResuelto<D, R> {
  readonly destino: DestinoDeEnvio;
  readonly resultado: R;
  /** Lo que se congeló con el envío; sirve para devolverlo a la persona si no se aplicó. */
  readonly datos: D;
}

/** Las clases de error que no dicen si el servidor aplicó la escritura: red, tiempo, 408, 429 y 5xx. */
const SIN_RESPUESTA = new Set(['sin-red', 'servidor']);
/** 401 y 403: salen del canal antes de mirar la clave; en un reintento no dicen nada del envío original. */
const ANTES_DE_LA_CLAVE = new Set(['sesion', 'credenciales', 'permiso']);

/** ¿La respuesta deja sin saber si el envío original se aplicó? Un reintento es más estricto que el primer envío. */
export function esSinRespuesta(r: ResultadoEnviable, reintento = false): boolean {
  if (r.ok) return false;
  const clase = r.error?.clase ?? '';
  if (SIN_RESPUESTA.has(clase) || r.error?.codigo === CODIGO_EN_PROCESO) return true;
  return reintento && ANTES_DE_LA_CLAVE.has(clase);
}

export class EnvioCongelado<D, R extends ResultadoEnviable> {
  private llamada: ((clave: string) => Promise<R>) | null = null;
  private clave: string | null = null;
  private congelados: D | null = null;
  /** Cambia al descartar: lo que responda de un envío de antes ya no es de nadie. */
  private vuelta = 0;
  private readonly _porConfirmar = signal(false);
  /** Hay un envío del que no se sabe si se aplicó. */
  readonly porConfirmar = this._porConfirmar.asReadonly();

  /**
   * Un envío nuevo, con clave nueva. Si hay uno por confirmar no sale nada (devuelve `null`): primero se reintenta ese.
   * `llamada` debe llevar el cuerpo y la versión ya fijados: es lo que se reenvía tal cual.
   */
  async enviar(
    datos: D,
    llamada: (clave: string) => Promise<R>,
  ): Promise<EnvioResuelto<D, R> | null> {
    if (this.llamada) return null;
    this.llamada = llamada;
    this.clave = claveNueva();
    this.congelados = datos;
    return this.responder(llamada(this.clave), false);
  }

  /** Repite el envío congelado: la misma llamada, el mismo cuerpo y la misma clave. */
  async reintentar(): Promise<EnvioResuelto<D, R> | null> {
    if (!this.llamada || this.clave === null) return null;
    return this.responder(this.llamada(this.clave), true);
  }

  /** La sesión terminó o la pantalla se limpió: el envío no pasa a la siguiente persona. */
  descartar(): void {
    this.vuelta++;
    this.llamada = null;
    this.clave = null;
    this.congelados = null;
    this._porConfirmar.set(false);
  }

  private async responder(
    respuesta: Promise<R>,
    reintento: boolean,
  ): Promise<EnvioResuelto<D, R> | null> {
    const vuelta = this.vuelta;
    const r = await respuesta;
    // Se descartó con el envío en el aire: ni vuelve a quedar por confirmar ni hay datos que entregar.
    return vuelta === this.vuelta ? this.resolver(r, reintento) : null;
  }

  private resolver(r: R, reintento: boolean): EnvioResuelto<D, R> {
    const datos = this.congelados as D;
    if (esSinRespuesta(r, reintento)) {
      this._porConfirmar.set(true);
      return { destino: 'por-confirmar', resultado: r, datos };
    }
    this.descartar();
    return { destino: r.ok ? 'aplicado' : 'no-aplicado', resultado: r, datos };
  }
}
