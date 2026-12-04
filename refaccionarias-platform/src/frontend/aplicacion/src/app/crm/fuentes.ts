import { Injectable, Injector, inject, signal } from '@angular/core';

/**
 * ¿Se muestra «Cotizaciones» en Seguimiento? Solo si el servidor dice que hay fuentes (SPEC-CRM-001 §6.1, punto 10).
 * Una consulta que falla no es «no hay cotizaciones»: se muestra y la pantalla dice el error con «Reintentar».
 * Las rutas cargan este archivo al arrancar: `CrmServicio` se trae en diferido, nunca por el barril `@nucleo/crm`.
 */
@Injectable({ providedIn: 'root' })
export class FuentesCrmServicio {
  private readonly injector = inject(Injector);
  private readonly _mostrar = signal(false);
  private consulta = 0;

  readonly mostrar = this._mostrar.asReadonly();

  async consultar(): Promise<void> {
    const mia = ++this.consulta;
    const api = await this.servicio().catch((e: unknown) => {
      // Sin el fragmento tampoco se sabe: se muestra, y el error sigue hacia quien detecta una versión nueva.
      if (mia === this.consulta) this._mostrar.set(true);
      throw e;
    });
    const r = await api.obtenerSeguimiento({ pagina: 1, tamano: 1 });
    if (mia !== this.consulta) return;
    this._mostrar.set(r.ok ? r.valor.fuentes.length > 0 : true);
  }

  private async servicio() {
    const { CrmServicio } = await import('@nucleo/crm/crm.servicio');
    return this.injector.get(CrmServicio);
  }
}
