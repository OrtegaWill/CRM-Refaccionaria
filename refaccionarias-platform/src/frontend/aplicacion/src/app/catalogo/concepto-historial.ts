import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import type { ErrorDeApi, RenglonDeHistorialDeConcepto } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { Aviso, Boton, DATOS_SUPERPOSICION } from '@ui';
import { mostrarFecha } from '../ter-cat/comun';

/**
 * Historial de un concepto (FR-CAT-014): cambios del concepto, del costo y de los precios, del más reciente al
 * más antiguo. Los renglones de costo solo llegan con `cat.costo.consultar`: aquí no se filtra nada.
 */
@Component({
  selector: 'app-concepto-historial',
  imports: [Aviso, Boton],
  template: `
    @if (error(); as e) {
      <ui-aviso tono="peligro" data-error>
        {{ e.mensaje }}
        <button uiBoton type="button" (click)="cargar()">Reintentar</button>
      </ui-aviso>
    }
    @if (renglones().length === 0 && !error()) {
      <p class="texto" data-vacio>Todavía no hay cambios registrados.</p>
    }
    <ul class="lista" aria-label="Historial del concepto">
      @for (r of renglones(); track r.id) {
        <li>
          <span>
            <strong>{{ fecha(r.creadoEn) }}</strong> · {{ r.usuario.nombre }} · {{ r.campo }}:
            {{ r.valorAnterior ?? '—' }} → {{ r.valorNuevo ?? '—' }}
            @if (r.motivo) {
              · {{ r.motivo }}
            }
          </span>
        </li>
      }
    </ul>
  `,
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConceptoHistorial {
  private readonly api = inject(CatalogoServicio);
  private readonly conceptoId = inject(DATOS_SUPERPOSICION) as string;
  protected readonly renglones = signal<readonly RenglonDeHistorialDeConcepto[]>([]);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected fecha = mostrarFecha;

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.error.set(null);
    const r = await this.api.historialDeConcepto(this.conceptoId, { pagina: 1, tamano: 50 });
    if (r.ok) this.renglones.set(r.valor.datos);
    else this.error.set(r.error);
  }
}
