import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  isDevMode,
  model,
} from '@angular/core';

export interface OpcionSegmentada<T = string> {
  readonly valor: T;
  readonly etiqueta: string;
  readonly deshabilitada?: boolean;
}

/**
 * Selector segmentado (diseno-interfaz.md §4): de 2 a 4 opciones excluyentes, por ejemplo vista
 * lista o tarjetas, o un periodo. Es un `role="radiogroup"` de botones `role="radio"`.
 *
 * - Una sola parada de Tab: la opción elegida (o la primera habilitada si no hay) lleva
 *   `tabindex="0"` y las demás `-1`.
 * - Flechas (derecha/abajo, izquierda/arriba) mueven y eligen, con vuelta al otro extremo y
 *   saltando las deshabilitadas; Inicio y Fin van a la primera y la última. Espacio elige la
 *   opción con foco.
 * - Con menos de 2 o más de 4 opciones lanza un error en desarrollo: para más opciones va un
 *   selector.
 *
 * Ejemplo: `<ui-segmentado etiqueta="Vista" [opciones]="vistas" [(valor)]="vista" />`
 */
@Component({
  selector: 'ui-segmentado',
  templateUrl: './segmentado.html',
  styleUrl: './segmentado.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'radiogroup', '[attr.aria-label]': 'etiqueta()' },
})
export class Segmentado<T = string> implements AfterViewInit {
  /** Nombre accesible del grupo («Vista»). */
  readonly etiqueta = input.required<string>();
  readonly opciones = input.required<readonly OpcionSegmentada<T>[]>();
  readonly valor = model<T | null>(null);

  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);

  /** Índice que recibe Tab: el elegido, o el primero habilitado. */
  protected readonly indiceTab = computed(() => {
    const opciones = this.opciones();
    const elegida = opciones.findIndex((o) => o.valor === this.valor() && !o.deshabilitada);
    return elegida >= 0 ? elegida : opciones.findIndex((o) => !o.deshabilitada);
  });

  ngAfterViewInit(): void {
    const n = this.opciones().length;
    if (isDevMode() && (n < 2 || n > 4)) {
      throw new Error(
        `El selector segmentado admite de 2 a 4 opciones y recibió ${n} (diseno-interfaz.md §4).`,
      );
    }
  }

  protected elegir(indice: number): void {
    const opcion = this.opciones()[indice];
    if (!opcion || opcion.deshabilitada) return;
    this.valor.set(opcion.valor);
  }

  protected alPulsar(evento: KeyboardEvent, indice: number): void {
    const opciones = this.opciones();
    let destino: number | null = null;
    switch (evento.key) {
      case 'ArrowRight':
      case 'ArrowDown':
        destino = this.vecino(indice, 1);
        break;
      case 'ArrowLeft':
      case 'ArrowUp':
        destino = this.vecino(indice, -1);
        break;
      case 'Home':
        destino = opciones.findIndex((o) => !o.deshabilitada);
        break;
      case 'End':
        destino = opciones.map((o) => !o.deshabilitada).lastIndexOf(true);
        break;
      case ' ':
        evento.preventDefault();
        this.elegir(indice);
        return;
      default:
        return;
    }
    evento.preventDefault();
    if (destino === null || destino < 0) return;
    this.elegir(destino);
    this.anfitrion.nativeElement.querySelectorAll<HTMLElement>('[role="radio"]')[destino]?.focus();
  }

  private vecino(desde: number, paso: 1 | -1): number | null {
    const opciones = this.opciones();
    for (let i = 1; i <= opciones.length; i++) {
      const candidato = (desde + paso * i + opciones.length * i) % opciones.length;
      if (!opciones[candidato].deshabilitada) return candidato;
    }
    return null;
  }
}
