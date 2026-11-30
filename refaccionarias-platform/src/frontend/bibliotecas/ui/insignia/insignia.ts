import { ChangeDetectionStrategy, Component, input } from '@angular/core';

export type TonoInsignia = 'correcto' | 'advertencia' | 'peligro' | 'informacion' | 'neutra';

/**
 * Insignia de estado (diseno-interfaz.md §4). El texto es obligatorio por construcción: nunca
 * es solo un punto de color. Ejemplo: `<ui-insignia tono="peligro" texto="Sin existencia" />`.
 */
@Component({
  selector: 'ui-insignia',
  template: `<span class="punto" aria-hidden="true"></span>{{ texto() }}`,
  styleUrl: './insignia.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[attr.data-tono]': 'tono()' },
})
export class Insignia {
  readonly tono = input<TonoInsignia>('neutra');
  readonly texto = input.required<string>();
}
