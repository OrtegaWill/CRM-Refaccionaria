import { computed, signal } from '@angular/core';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { sinServidor } from './sin-conexion';

/** Clases de error en las que no se sabe si quedó guardado (la respuesta se perdió). */
const SIN_RESPUESTA = new Set(['sin-red', 'servidor']);

/**
 * Una escritura de la orden con su `IntentoLogico` (IT-602): el mismo cuerpo repite la `Idempotency-Key`. Si la
 * respuesta se pierde, el envío queda congelado: no sale otro distinto hasta repetir ese igual y tener respuesta.
 */
export class EscrituraConIntento {
  private readonly intento = new IntentoLogico();
  private readonly _enviando = signal(false);
  private pendiente: (() => Promise<void>) | null = null;
  private readonly _porConfirmar = signal(false);

  readonly sinServidor = sinServidor();
  readonly enviando = this._enviando.asReadonly();
  readonly porConfirmar = this._porConfirmar.asReadonly();
  /** Para cerrar o cancelar: con uno en vuelo o por confirmar no se suelta. */
  readonly ocupado = computed(() => this._enviando() || this._porConfirmar());
  /** Para los botones que escriben. */
  readonly bloqueado = computed(() => this.ocupado() || this.sinServidor());

  async enviar<T>(
    cuerpo: unknown,
    llamada: (clave: string) => Promise<ResultadoApi<T>>,
    alResolver: (r: ResultadoApi<T>) => void | Promise<void>,
  ): Promise<void> {
    if (this.bloqueado()) return;
    this.pendiente = async () => {
      const r = await this.intento.ejecutar(cuerpo, llamada);
      if (!r.ok && SIN_RESPUESTA.has(r.error.clase)) {
        this._porConfirmar.set(true);
        return;
      }
      this._porConfirmar.set(false);
      this.pendiente = null;
      await alResolver(r);
    };
    await this.correr();
  }

  /** Repite el envío congelado, igual y con la misma clave. */
  async reintentar(): Promise<void> {
    if (this._enviando() || this.sinServidor() || !this._porConfirmar()) return;
    await this.correr();
  }

  private async correr(): Promise<void> {
    const paso = this.pendiente;
    if (!paso) return;
    this._enviando.set(true);
    try {
      await paso();
    } finally {
      this._enviando.set(false);
    }
  }
}
