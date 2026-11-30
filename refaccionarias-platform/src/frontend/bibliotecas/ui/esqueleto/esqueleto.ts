import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { ALTO_FILA_BASE, altoDeFilaValido } from '../tabla/alto-fila';

export type TipoEsqueleto = 'lineas' | 'filas';

/**
 * Esqueleto de carga (diseno-interfaz.md §4): líneas de texto o filas de tabla. Nunca bloquea la
 * pantalla completa: ocupa solo el lugar del contenido que viene. Es una región de estado con
 * `aria-busy` y el texto «Cargando» para lector de pantalla; las barras son decorativas.
 * Ejemplo: `<ui-esqueleto tipo="filas" [cantidad]="6" />`.
 */
@Component({
  selector: 'ui-esqueleto',
  templateUrl: './esqueleto.html',
  styleUrl: './esqueleto.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    role: 'status',
    'aria-busy': 'true',
    '[attr.data-tipo]': 'tipo()',
  },
})
export class Esqueleto {
  readonly tipo = input<TipoEsqueleto>('lineas');
  readonly cantidad = input(3);
  /** Alto de cada fila en px, entre 50 y 62 (solo tipo `filas`). */
  readonly altoFila = input(ALTO_FILA_BASE);
  /** Texto para lector de pantalla. */
  readonly texto = input('Cargando');

  protected readonly elementos = computed(() =>
    Array.from({ length: Math.max(1, Math.floor(this.cantidad())) }, (_, i) => i),
  );
  protected readonly alto = computed(() => altoDeFilaValido(this.altoFila()));
}
