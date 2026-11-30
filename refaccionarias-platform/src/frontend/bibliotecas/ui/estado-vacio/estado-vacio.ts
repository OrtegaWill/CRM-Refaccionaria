import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  isDevMode,
} from '@angular/core';
import {
  LucideCircleAlert,
  LucideDynamicIcon,
  LucideIconInput,
  LucideInbox,
  LucideSearchX,
} from '@lucide/angular';

export type VarianteEstadoVacio = 'sin-datos' | 'sin-resultados' | 'error';

const ICONOS: Record<VarianteEstadoVacio, LucideIconInput> = {
  'sin-datos': LucideInbox,
  'sin-resultados': LucideSearchX,
  error: LucideCircleAlert,
};

/**
 * Estado vacío (diseno-interfaz.md §4). Tres variantes: sin datos, sin resultados y error.
 * Siempre ofrece la siguiente acción: se proyecta dentro con el atributo `accion`; si falta, en
 * desarrollo el componente lanza un error. El de error es `role="alert"`; los demás, una región
 * de estado. Ejemplo:
 * `<ui-estado-vacio variante="sin-resultados" titulo="Sin resultados"
 *    descripcion="Prueba con otro código."><button uiBoton accion>Limpiar búsqueda</button></ui-estado-vacio>`
 */
@Component({
  selector: 'ui-estado-vacio',
  imports: [LucideDynamicIcon],
  templateUrl: './estado-vacio.html',
  styleUrl: './estado-vacio.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[attr.data-variante]': 'variante()',
    '[attr.role]': 'variante() === "error" ? "alert" : "status"',
  },
})
export class EstadoVacio implements AfterViewInit {
  readonly variante = input<VarianteEstadoVacio>('sin-datos');
  readonly titulo = input.required<string>();
  readonly descripcion = input<string | null>(null);

  protected readonly icono = computed(() => ICONOS[this.variante()]);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);

  ngAfterViewInit(): void {
    if (isDevMode() && !this.anfitrion.nativeElement.querySelector('.acciones > *')) {
      throw new Error(
        'Un estado vacío siempre ofrece la siguiente acción (diseno-interfaz.md §4).',
      );
    }
  }
}
