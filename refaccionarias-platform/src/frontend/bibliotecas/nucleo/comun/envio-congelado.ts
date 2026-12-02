import { signal } from '@angular/core';
import { claveNueva } from '../idempotencia/idempotencia';

/**
 * Envío sin respuesta (IT-030, revisión): cuando una escritura que mueve inventario no recibe respuesta (red caída, tiempo
 * agotado, 502, 503, 504), NO se sabe si el servidor la aplicó. Repetirla con otra clave, o recalculada, podría contarla
 * dos veces. Por eso el envío se **congela** con su cuerpo, su versión y su clave exactos, hasta tener una respuesta
 * definitiva:
 * - Sin respuesta: queda «por confirmar»; lo único que sale después es ESE MISMO envío con la MISMA clave. Nada lo
 *   recalcula ni lo edita, y no sale ningún envío nuevo mientras tanto.
 * - 2xx (también la respuesta guardada que devuelve el servidor para la misma clave): ya se aplicó; se descarta.
 * - Cualquier otra respuesta (409, 422, 403…): NO se aplicó; se descarta y quien lo envió recupera sus `datos`.
 * El servidor responde con lo guardado a la misma clave y el mismo cuerpo aunque la versión del documento ya haya
 * cambiado (`IdempotenciaMiddleware`: busca la clave antes de ejecutar nada), y una respuesta 5xx revierte la operación.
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

/** Las clases de error que no dicen si el servidor aplicó la escritura. */
const SIN_RESPUESTA = new Set(['sin-red', 'servidor']);

export const esSinRespuesta = (r: ResultadoEnviable): boolean =>
  !r.ok && SIN_RESPUESTA.has(r.error?.clase ?? '');

export class EnvioCongelado<D, R extends ResultadoEnviable> {
  private llamada: ((clave: string) => Promise<R>) | null = null;
  private clave: string | null = null;
  private congelados: D | null = null;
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
    return this.resolver(await llamada(this.clave));
  }

  /** Repite el envío congelado: la misma llamada, el mismo cuerpo y la misma clave. */
  async reintentar(): Promise<EnvioResuelto<D, R> | null> {
    if (!this.llamada || this.clave === null) return null;
    return this.resolver(await this.llamada(this.clave));
  }

  /** La sesión terminó o la pantalla se limpió: el envío no pasa a la siguiente persona. */
  descartar(): void {
    this.llamada = null;
    this.clave = null;
    this.congelados = null;
    this._porConfirmar.set(false);
  }

  private resolver(r: R): EnvioResuelto<D, R> {
    const datos = this.congelados as D;
    if (esSinRespuesta(r)) {
      this._porConfirmar.set(true);
      return { destino: 'por-confirmar', resultado: r, datos };
    }
    this.descartar();
    return { destino: r.ok ? 'aplicado' : 'no-aplicado', resultado: r, datos };
  }
}
