import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * Un indicador (diseño 2026-12, prototipo aprobado; IT-837): título tenue, cifra grande y una línea de contexto. Va dentro
 * de `<ui-indicadores>`. Como `<a ui-indicador [routerLink]>cifra</a>` es un enlace (el de Inicio). La cifra llega por `cifra` o
 * proyectada, para que la pantalla le ponga su propio atributo de prueba. La nota se pinta si llega, aunque sea vacía.
 */
@Component({
  selector: 'ui-indicador, a[ui-indicador]',
  template: `
    <span class="titulo">{{ titulo() }}</span>
    <strong class="cifra">{{ cifra() }}<ng-content /></strong>
    @if (nota() !== undefined) {
      <small class="nota">{{ nota() }}</small>
    }
  `,
  styleUrl: './indicador.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'indicador', '[class.acento]': 'acento()' },
})
export class TarjetaIndicador {
  readonly titulo = input.required<string>();
  readonly cifra = input<string>('');
  readonly nota = input<string | undefined>(undefined);
  readonly acento = input<boolean>(false);
}
