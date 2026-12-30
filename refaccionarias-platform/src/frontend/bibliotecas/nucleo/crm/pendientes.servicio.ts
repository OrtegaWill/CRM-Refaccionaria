import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import type { ErrorDeApi } from '../comun/llamar-api';
import { CrmServicio } from './crm.servicio';
import type { Pendientes } from './crm.tipos';

/** Cada cuánto se vuelve a pedir `GET /crm/pendientes` con la ventana visible (punto 10, «Avisos»). */
export const INTERVALO_DE_PENDIENTES_MS = 5 * 60_000;

/**
 * El número junto a «Seguimiento» en el menú y los datos de «Mis pendientes» (SPEC-CRM-001 §6.1, punto 10).
 * El número lo da el servidor: vencidas más las de hoy. Si una consulta falla se conserva el último número y no
 * se interrumpe a nadie; sin sesión (`detener`) no queda nada. Quien lo conecte pide `refrescar()` al iniciar
 * sesión y al guardar algo de CRM; `iniciar()` agrega el sondeo de 5 minutos.
 */
@Injectable({ providedIn: 'root' })
export class PendientesCrmServicio {
  private readonly api = inject(CrmServicio);
  private readonly _datos = signal<Pendientes | null>(null);
  private temporizador: ReturnType<typeof setInterval> | null = null;
  private consulta = 0;

  readonly datos = this._datos.asReadonly();
  /** Hay al menos una fuente de seguimiento (cotizaciones): sirve para mostrar u ocultar «Cotizaciones» en el menú. */
  readonly hayFuentes = computed(() => (this._datos()?.documentos.length ?? 0) > 0);
  /** Vencidas y para hoy; 0 si aún no se sabe. */
  readonly contador = computed(() => {
    const d = this._datos();
    return d ? d.vencidas + d.paraHoy : 0;
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.detener());
  }

  /** Devuelve el error si la consulta falló (se conserva el último dato); `null` si salió bien o quedó superada. */
  async refrescar(): Promise<ErrorDeApi | null> {
    const mia = ++this.consulta;
    const r = await this.api.obtenerPendientes();
    // Una respuesta que llega después de otra más nueva no la pisa; un error conserva lo último.
    if (mia !== this.consulta) return null;
    if (r.ok) {
      this._datos.set(r.valor);
      return null;
    }
    return r.error;
  }

  iniciar(): void {
    this.pausar();
    void this.refrescar();
    this.temporizador = setInterval(() => {
      if (typeof document === 'undefined' || document.visibilityState === 'visible')
        void this.refrescar();
    }, INTERVALO_DE_PENDIENTES_MS);
  }

  /**
   * IT-1336, punto 3: detiene el sondeo y descarta la consulta en camino, pero conserva lo último que se mostró (pantalla
   * bloqueada). `iniciar()` lo vuelve a pedir.
   */
  pausar(): void {
    if (this.temporizador) clearInterval(this.temporizador);
    this.temporizador = null;
    this.consulta++;
  }

  /** Sin sesión o con otro usuario: además de pausar, no queda nada. */
  detener(): void {
    this.pausar();
    this._datos.set(null);
  }
}
