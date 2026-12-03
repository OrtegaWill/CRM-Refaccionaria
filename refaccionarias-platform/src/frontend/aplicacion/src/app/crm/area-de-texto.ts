import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';

let siguiente = 0;

/**
 * Área de texto de varias líneas para lo que se habló, el resultado o el asunto largo. `Enter` es salto de línea
 * (SPEC-CRM-001 §6.1, punto 10): se guarda con el botón. Lo escrito vive solo en la señal `valor` de la pantalla:
 * ni en la dirección, ni en el almacenamiento del navegador (punto 8).
 */
@Component({
  selector: 'app-area-de-texto',
  template: `
    <label class="etiqueta" [for]="id">{{ etiqueta() }}</label>
    <textarea
      [id]="id"
      class="area"
      [rows]="filas()"
      [value]="valor()"
      [disabled]="deshabilitado()"
      [attr.aria-invalid]="error() ? 'true' : null"
      [attr.aria-describedby]="idAyuda + (error() ? ' ' + idError : '')"
      (input)="valor.set($any($event.target).value)"
    ></textarea>
    <p class="ayuda" [id]="idAyuda">{{ ayuda() }}</p>
    @if (error(); as e) {
      <p class="error" [id]="idError" role="alert">{{ e }}</p>
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: var(--space-1);
    }
    .etiqueta {
      color: var(--text-2);
      font: var(--text-small);
      font-weight: 600;
    }
    .area {
      width: 100%;
      padding: var(--space-2) var(--space-3);
      border: 1px solid var(--border);
      border-radius: var(--radius-md);
      background: var(--surface);
      color: var(--text);
      font: var(--text-body);
      resize: vertical;
    }
    .area:hover:not(:disabled) {
      border-color: var(--border-strong);
    }
    .area:focus-visible {
      outline: 2px solid var(--focus);
      outline-offset: 0;
      border-color: var(--primary);
    }
    .area[aria-invalid='true'] {
      border-color: var(--danger);
    }
    .area:disabled {
      background: var(--surface-3);
      color: var(--text-3);
      cursor: not-allowed;
    }
    .ayuda {
      margin: 0;
      color: var(--text-2);
      font: var(--text-small);
    }
    .error {
      margin: 0;
      color: var(--danger);
      font: var(--text-small);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AreaDeTexto {
  readonly etiqueta = input.required<string>();
  readonly valor = model('');
  readonly ayuda = input('');
  readonly error = input<string | null>(null);
  readonly filas = input(4);
  readonly deshabilitado = input(false);

  private readonly n = ++siguiente;
  protected readonly id = `area-texto-${this.n}`;
  protected readonly idAyuda = `area-texto-ayuda-${this.n}`;
  protected readonly idError = `area-texto-error-${this.n}`;
}
