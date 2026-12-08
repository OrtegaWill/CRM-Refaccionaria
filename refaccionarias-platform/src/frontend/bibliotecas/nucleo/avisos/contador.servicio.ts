import { Injectable, inject, signal } from '@angular/core';
import { AvisosServicio } from './avisos.servicio';
import type { ResumenDeAvisos } from './avisos.tipos';

/**
 * El número de la campana (SPEC-CORE-003 §6.2). Lo da el servidor; aquí no se calcula. Se refresca al abrir y al
 * cambiar de pantalla; sin empuje. Un error conserva el último número y no interrumpe a nadie; una respuesta que llega
 * después de otra más nueva no la pisa.
 */
@Injectable({ providedIn: 'root' })
export class ContadorDeAvisosServicio {
  private readonly api = inject(AvisosServicio);
  private readonly _resumen = signal<ResumenDeAvisos | null>(null);
  private consulta = 0;

  readonly resumen = this._resumen.asReadonly();

  async refrescar(): Promise<void> {
    const mia = ++this.consulta;
    const r = await this.api.resumen();
    if (mia === this.consulta && r.ok) this._resumen.set(r.valor);
  }

  /** Sin sesión no queda nada. */
  olvidar(): void {
    this.consulta++;
    this._resumen.set(null);
  }
}
