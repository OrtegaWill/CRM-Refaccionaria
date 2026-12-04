import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { FiscalServicio } from '@nucleo/fiscal';
import type { Comprobante, ErrorDeApi } from '@nucleo/fiscal';
import { Aviso, Boton, DATOS_SUPERPOSICION, Esqueleto, SuperposicionServicio } from '@ui';
import { INTERVALOS_FISCALES, repetir, sigueEnMovimiento } from './comprobante-comun';
import { ComprobanteVista } from './comprobante-vista';

export interface DatosDeComprobantePanel {
  readonly id: string;
}

/** El detalle de un comprobante. Mientras pueda cambiar solo, se vuelve a leer cada 5 segundos (punto 17). */
@Component({
  selector: 'app-comprobante-panel',
  imports: [Aviso, Boton, ComprobanteVista, Esqueleto],
  template: `
    @if (error(); as e) {
      <ui-aviso tono="peligro" data-error-comprobante>
        {{ e.mensaje }}
        <button uiBoton type="button" (click)="cargar()">Reintentar</button>
      </ui-aviso>
    }
    @if (comprobante(); as c) {
      <app-comprobante-vista [comprobante]="c" />
    } @else if (!error()) {
      <ui-esqueleto tipo="lineas" [cantidad]="6" texto="Cargando el comprobante" />
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ComprobantePanel {
  private readonly api = inject(FiscalServicio);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeComprobantePanel;
  protected readonly comprobante = signal<Comprobante | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);

  constructor() {
    void this.cargar();
    const detener = repetir(
      inject(INTERVALOS_FISCALES).dialogo,
      () => {
        const c = this.comprobante();
        return c !== null && sigueEnMovimiento(c.estado);
      },
      () => this.cargar(),
    );
    inject(DestroyRef).onDestroy(detener);
  }

  protected async cargar(): Promise<void> {
    const r = await this.api.obtenerComprobante(this.datos.id);
    if (r.ok) {
      this.comprobante.set(r.valor);
      this.error.set(null);
    } else this.error.set(r.error);
  }
}

export function abrirComprobanteFiscal(superposicion: SuperposicionServicio, id: string) {
  return superposicion.abrirPanel<void, DatosDeComprobantePanel>(ComprobantePanel, {
    titulo: 'Comprobante fiscal',
    datos: { id },
  });
}
