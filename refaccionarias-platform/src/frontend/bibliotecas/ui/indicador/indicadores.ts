import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * Franja de indicadores (diseño 2026-12, prototipo aprobado; IT-837): región (con nombre accesible si lleva `etiqueta`) y rejilla que se acomoda
 * al ancho; en celular, dos por renglón. Ejemplo:
 * `<ui-indicadores etiqueta="Indicadores de ventas"><ui-indicador titulo="Vendido hoy" cifra="$1,200.00" /></ui-indicadores>`.
 */
@Component({
  selector: 'ui-indicadores',
  template: `<section class="indicadores" [attr.aria-label]="etiqueta()"><ng-content /></section>`,
  styleUrl: './indicadores.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FranjaIndicadores {
  readonly etiqueta = input<string | undefined>(undefined);
}
