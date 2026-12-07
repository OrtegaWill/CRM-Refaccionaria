import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  model,
  signal,
} from '@angular/core';
import { Selector } from '@ui/pesados';
import type { OpcionSelector } from '@ui/pesados';
import { RequisicionesServicio } from './requisicion.servicio';
import type { Requisicion } from './requisicion.servicio';

/**
 * Elige una requisición con algo pendiente (IT-402). Lee las primeras 50 del servidor con `pendientes`; un error se dice como
 * error, no como lista vacía. `elegida` entrega la requisición completa para quien necesita sus líneas.
 */
@Component({
  selector: 'app-selector-requisicion',
  imports: [Selector],
  template: `
    <ui-selector
      [etiqueta]="etiqueta()"
      [marcador]="marcador()"
      [opciones]="opciones()"
      [error]="error()"
      [deshabilitado]="deshabilitado()"
      [(valor)]="valor"
    />
    @if (falla()) {
      <p class="ayuda" role="alert" data-error-requisiciones>{{ falla() }}</p>
    }
  `,
  styles: ':host { display: flex; flex-direction: column; gap: var(--space-2); }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectorRequisicion {
  readonly etiqueta = input('Requisición');
  readonly marcador = input('Elige la requisición');
  readonly valor = model<string | null>(null);
  readonly error = input<string | null>(null);
  readonly deshabilitado = input(false);

  private readonly api = inject(RequisicionesServicio);
  private readonly lista = signal<readonly Requisicion[]>([]);
  protected readonly falla = signal<string | null>(null);

  protected readonly opciones = computed<OpcionSelector[]>(() =>
    this.lista().map((r) => ({
      valor: r.id,
      etiqueta: r.area ? `${r.folio} · ${r.area}` : r.folio,
    })),
  );

  constructor() {
    void this.cargar();
  }

  private async cargar(): Promise<void> {
    const r = await this.api.listar({ pagina: 1, tamano: 50, pendientes: true });
    if (r.ok) this.lista.set(r.valor.datos);
    else this.falla.set(r.error.mensaje);
  }
}
