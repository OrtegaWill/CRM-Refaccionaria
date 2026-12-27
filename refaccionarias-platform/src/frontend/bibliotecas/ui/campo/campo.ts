import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { Icono, IconoUi } from '../iconos/icono';

let siguiente = 0;

/**
 * Campo de texto con etiqueta (diseno-interfaz.md §4). La etiqueta va arriba y es obligatoria
 * (`<label>` nativo). El error va debajo y debe decir cómo corregirlo; marca `aria-invalid` y
 * se enlaza con `aria-describedby`. Ejemplo:
 * `<ui-campo etiqueta="Nombre" [(valor)]="nombre" error="Escribe el nombre para registrar al cliente." />`
 * Un elemento con el atributo `sufijo` se proyecta dentro del control (posición relativa), p. ej. un calendario.
 */
@Component({
  selector: 'ui-campo',
  imports: [Icono],
  templateUrl: './campo.html',
  styleUrl: './campo.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Campo {
  readonly etiqueta = input.required<string>();
  readonly valor = model('');
  readonly tipo = input<'text' | 'search' | 'email' | 'tel' | 'number' | 'password'>('text');
  readonly marcador = input('');
  readonly icono = input<IconoUi | null>(null);
  /** Mensaje de error; vacío o ausente significa sin error. */
  readonly error = input<string | null>(null);
  readonly deshabilitado = input(false);
  /** Valor del atributo `autocomplete` del control; sin valor no se emite el atributo. */
  readonly autocompletado = input<string | null>(null);

  private readonly numero = siguiente++;
  protected readonly id = `ui-campo-${this.numero}`;
  protected readonly idError = `ui-campo-error-${this.numero}`;
  protected readonly hayError = computed(() => !!this.error());

  protected alEscribir(evento: Event): void {
    this.valor.set((evento.target as HTMLInputElement).value);
  }
}
