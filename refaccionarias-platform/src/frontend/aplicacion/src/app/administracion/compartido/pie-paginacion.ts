import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { Boton } from '@ui';

/**
 * Pie de las listas paginadas de CORE (IT-020): «Página 1 de 3 · 120 elementos» y Primero/Anterior/Siguiente/Último
 * (diseño 2026-12: botones compactos, regla de Will).
 */
@Component({
  selector: 'app-pie-paginacion',
  imports: [Boton],
  template: `
    <footer class="pie">
      <span data-resumen
        >Página {{ pagina() }} de {{ paginas() }} · {{ total() }} {{ elementos() }}</span
      >
      <span class="botones">
        <button
          uiBoton
          tamano="compacto"
          type="button"
          data-primero
          [disabled]="pagina() <= 1 || cargando()"
          (click)="ir.emit(1)"
        >
          Primero
        </button>
        <button
          uiBoton
          tamano="compacto"
          type="button"
          data-anterior
          [disabled]="pagina() <= 1 || cargando()"
          (click)="ir.emit(pagina() - 1)"
        >
          Anterior
        </button>
        <button
          uiBoton
          tamano="compacto"
          type="button"
          data-siguiente
          [disabled]="pagina() >= paginas() || cargando()"
          (click)="ir.emit(pagina() + 1)"
        >
          Siguiente
        </button>
        <button
          uiBoton
          tamano="compacto"
          type="button"
          data-ultimo
          [disabled]="pagina() >= paginas() || cargando()"
          (click)="ir.emit(paginas())"
        >
          Último
        </button>
      </span>
    </footer>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PiePaginacion {
  readonly pagina = input.required<number>();
  readonly total = input.required<number>();
  readonly tamano = input.required<number>();
  readonly cargando = input(false);
  /** Sustantivo en plural para el resumen. */
  readonly elementos = input('elementos');
  readonly ir = output<number>();

  protected readonly paginas = computed(() => Math.max(1, Math.ceil(this.total() / this.tamano())));
}
