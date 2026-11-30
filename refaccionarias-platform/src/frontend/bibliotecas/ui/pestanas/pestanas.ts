import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  model,
  signal,
} from '@angular/core';

export interface Pestana {
  /** Identificador estable de la sección. */
  readonly clave: string;
  readonly etiqueta: string;
  readonly deshabilitada?: boolean;
}

export type ActivacionPestanas = 'automatica' | 'manual';

let siguiente = 0;

/**
 * Pestañas subrayadas (diseno-interfaz.md §4): solo para las secciones de una ficha, nunca para
 * navegar entre módulos. Patrón WAI-ARIA de pestañas: `tablist`, `tab` y un `tabpanel`.
 *
 * - `[(activa)]` es la clave de la pestaña elegida (si falta, la primera habilitada).
 * - El contenido de la sección activa se proyecta dentro del panel; quien lo usa decide qué
 *   mostrar según `activa` (por ejemplo, con `@switch`).
 * - Una sola parada de Tab en la lista (la pestaña activa); la siguiente Tab entra al panel.
 * - Flechas izquierda y derecha mueven el foco (con vuelta al otro extremo, sin las deshabilitadas);
 *   Inicio y Fin van a la primera y la última.
 * - `activacion="automatica"` (por omisión) elige la pestaña al mover el foco; `"manual"` solo la
 *   elige con Enter o Espacio, y conviene cuando mostrar la sección cuesta tiempo.
 *
 * Ejemplo: `<ui-pestanas etiqueta="Secciones de la ficha" [pestanas]="secciones" [(activa)]="seccion">
 *   @if (seccion() === 'datos') { … } </ui-pestanas>`
 */
@Component({
  selector: 'ui-pestanas',
  templateUrl: './pestanas.html',
  styleUrl: './pestanas.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Pestanas {
  /** Nombre accesible de la lista de pestañas. */
  readonly etiqueta = input.required<string>();
  readonly pestanas = input.required<readonly Pestana[]>();
  readonly activa = model<string | null>(null);
  readonly activacion = input<ActivacionPestanas>('automatica');

  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly numero = siguiente++;
  protected readonly idPanel = `ui-pestanas-panel-${this.numero}`;

  /** Pestaña con foco de teclado cuando la activación es manual. */
  private readonly enfocada = signal<number | null>(null);

  protected readonly indiceActivo = computed(() => {
    const lista = this.pestanas();
    const pedida = lista.findIndex((p) => p.clave === this.activa() && !p.deshabilitada);
    return pedida >= 0 ? pedida : lista.findIndex((p) => !p.deshabilitada);
  });
  /** Pestaña que recibe Tab: la que tuvo el foco por flechas, o la activa. */
  protected readonly indiceTab = computed(() => this.enfocada() ?? this.indiceActivo());

  protected idPestana(indice: number): string {
    return `ui-pestanas-${this.numero}-${indice}`;
  }

  protected elegir(indice: number): void {
    const p = this.pestanas()[indice];
    if (!p || p.deshabilitada) return;
    this.enfocada.set(null);
    this.activa.set(p.clave);
  }

  protected alPulsar(evento: KeyboardEvent, indice: number): void {
    const lista = this.pestanas();
    let destino: number | null = null;
    switch (evento.key) {
      case 'ArrowRight':
        destino = this.vecino(indice, 1);
        break;
      case 'ArrowLeft':
        destino = this.vecino(indice, -1);
        break;
      case 'Home':
        destino = lista.findIndex((p) => !p.deshabilitada);
        break;
      case 'End':
        destino = lista.map((p) => !p.deshabilitada).lastIndexOf(true);
        break;
      case 'Enter':
      case ' ':
        evento.preventDefault();
        this.elegir(indice);
        return;
      default:
        return;
    }
    evento.preventDefault();
    if (destino === null || destino < 0) return;
    if (this.activacion() === 'automatica') this.elegir(destino);
    else this.enfocada.set(destino);
    this.anfitrion.nativeElement.querySelectorAll<HTMLElement>('[role="tab"]')[destino]?.focus();
  }

  protected alSalir(evento: FocusEvent): void {
    const destino = evento.relatedTarget as Node | null;
    if (destino && (evento.currentTarget as HTMLElement).contains(destino)) return;
    this.enfocada.set(null);
  }

  private vecino(desde: number, paso: 1 | -1): number | null {
    const lista = this.pestanas();
    for (let i = 1; i <= lista.length; i++) {
      const candidato = (desde + paso * i + lista.length * i) % lista.length;
      if (!lista[candidato].deshabilitada) return candidato;
    }
    return null;
  }
}
