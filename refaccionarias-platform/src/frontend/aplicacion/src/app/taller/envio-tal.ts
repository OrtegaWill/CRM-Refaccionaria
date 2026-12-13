import { computed, signal } from '@angular/core';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { sinServidor } from './sin-conexion';

export const MENSAJE_POR_CONFIRMAR =
  'No sabemos si se guardó. Repita el mismo envío antes de cambiar nada.';

/** Lo que otra persona cambió (409, también el de versión obsoleta): se vuelve a leer; nunca se reenvía solo. */
export const esConflicto = (e: { readonly clase: string }): boolean =>
  e.clase === 'conflicto' || e.clase === 'version';

/**
 * Un envío de escritura de la orden: una sola a la vez y, sin respuesta, congelado con su cuerpo y su clave hasta que
 * el servidor conteste (IT-182). Devuelve `null` cuando no hay nada que hacer (ya había uno en vuelo o quedó por
 * confirmar); en los demás casos, la respuesta definitiva.
 */
export class EnvioDeOrden {
  private readonly congelado = new EnvioCongelado<null, ResultadoApi<unknown>>();
  private readonly _enviando = signal(false);
  private alResolver: ((r: ResultadoApi<unknown>) => void | Promise<void>) | null = null;

  readonly enviando = this._enviando.asReadonly();
  readonly porConfirmar = this.congelado.porConfirmar;
  readonly ocupado = computed(() => this._enviando() || this.porConfirmar());
  /** Sin servidor nada sale: ni un envío nuevo ni la repetición del congelado, que conserva cuerpo y clave. */
  readonly sinServidor = sinServidor();
  /** Para los botones que escriben. Cerrar o cancelar usan `ocupado`. */
  readonly bloqueado = computed(() => this.ocupado() || this.sinServidor());

  async enviar<T>(
    llamada: (clave: string) => Promise<ResultadoApi<T>>,
    alResolver: (r: ResultadoApi<T>) => void | Promise<void>,
  ): Promise<void> {
    if (this.bloqueado()) return;
    this.alResolver = alResolver as (r: ResultadoApi<unknown>) => void | Promise<void>;
    await this.seguir(() => this.congelado.enviar(null, llamada));
  }

  async reintentar(): Promise<void> {
    if (this._enviando() || this.sinServidor()) return;
    await this.seguir(() => this.congelado.reintentar());
  }

  private async seguir(
    paso: () => ReturnType<EnvioCongelado<null, ResultadoApi<unknown>>['reintentar']>,
  ): Promise<void> {
    this._enviando.set(true);
    try {
      const r = await paso();
      if (r && r.destino !== 'por-confirmar') await this.alResolver?.(r.resultado);
    } finally {
      this._enviando.set(false);
    }
  }
}

/**
 * El identificador que la terminal pone a una entrega, devolución o sustitución (SPEC-TAL-003 §6.1 punto 1): la misma
 * captura conserva el mismo (así una autorización pedida para ella sirve al reenviarla y el servidor la reconoce);
 * otra captura, otro. Se olvida cuando quedó guardada.
 */
export class IdDeCaptura {
  private firma: string | null = null;
  private id = '';

  de(captura: unknown): string {
    const firma = JSON.stringify(captura);
    if (firma !== this.firma) {
      this.firma = firma;
      this.id = uuidV7();
    }
    return this.id;
  }

  olvidar(): void {
    this.firma = null;
  }
}
