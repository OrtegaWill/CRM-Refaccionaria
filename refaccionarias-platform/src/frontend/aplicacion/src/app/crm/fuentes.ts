import { Injectable, inject, signal } from '@angular/core';
import { CrmServicio } from '@nucleo/crm';

/**
 * ¿Se muestra «Cotizaciones» en Seguimiento? Solo si el servidor dice que hay fuentes (SPEC-CRM-001 §6.1, punto 10).
 * Una consulta que falla no es «no hay cotizaciones»: se muestra y la pantalla dice el error con «Reintentar».
 */
@Injectable({ providedIn: 'root' })
export class FuentesCrmServicio {
  private readonly api = inject(CrmServicio);
  private readonly _mostrar = signal(false);
  private consulta = 0;

  readonly mostrar = this._mostrar.asReadonly();

  async consultar(): Promise<void> {
    const mia = ++this.consulta;
    const r = await this.api.obtenerSeguimiento({ pagina: 1, tamano: 1 });
    if (mia !== this.consulta) return;
    this._mostrar.set(r.ok ? r.valor.fuentes.length > 0 : true);
  }
}
