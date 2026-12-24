import {
  ChangeDetectionStrategy,
  Component,
  Directive,
  ElementRef,
  Injectable,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { ALTO_FILA_BASE, filasQueCaben } from './alto-fila';

/** Tamaño de página con el interruptor «Ver 50 filas» encendido (DEC-255). */
export const FILAS_EN_PAGINA = 50;
/** Alto de la tarjeta que no es cuerpo: encabezado de la tabla (`--control-md`, 36 px) y sus dos bordes. */
const ALTO_FUERA_DEL_CUERPO = 36 + 2;
/** Alto aproximado de lo que rodea a la tabla (cabecera, barra de estado, título, pie, márgenes): para la primera estimación. */
const ALTO_ALREDEDOR = 300;

/**
 * Filas por página de las listas (DEC-255; IT-481 y IT-485): una sola preferencia para todas las pantallas con tabla.
 * Apagado (por omisión): tantas filas como quepan en la ventana sin desplazar, y el tamaño se recalcula al redimensionar.
 * Encendido: 50 filas y la página crece. La pantalla pide al servidor `tamano()`; no usa constantes propias.
 */
@Injectable({ providedIn: 'root' })
export class FilasServicio {
  /**
   * Interruptor «Ver 50 filas». Encendido por omisión (diseño 2026-12, regla de Will): se cargan 50 filas y la tabla se
   * desplaza sola con el encabezado fijo. Apagado, la tarjeta llena el alto libre con las filas que caben (DEC-255).
   */
  readonly ver50 = signal(true);
  /** Tarjeta que llena el alto libre (interruptor apagado). */
  readonly ajustar = computed(() => !this.ver50());
  /**
   * Filas que caben sin desplazar. Antes de medir, una estimación por el alto de la ventana (así lo normal es no pedir
   * dos veces); sin `ResizeObserver` (pruebas), 50.
   */
  readonly ajustadas = signal(estimacionInicial());
  /** Tamaño de página que se pide al servidor. */
  readonly tamano = computed(() => (this.ver50() ? FILAS_EN_PAGINA : this.ajustadas()));

  /** Cuántas filas caben dado el alto del contenedor de la tabla. Un alto 0 (sin medir) no cambia nada. */
  ajustarA(altoDelContenedor: number): void {
    if (altoDelContenedor <= 0) return;
    this.ajustadas.set(
      filasQueCaben(altoDelContenedor - ALTO_FUERA_DEL_CUERPO, ALTO_FILA_BASE, 1, FILAS_EN_PAGINA),
    );
  }
}

function estimacionInicial(): number {
  if (typeof ResizeObserver === 'undefined' || typeof window === 'undefined')
    return FILAS_EN_PAGINA;
  return filasQueCaben(window.innerHeight - ALTO_ALREDEDOR, ALTO_FILA_BASE, 1, FILAS_EN_PAGINA);
}

/**
 * Se pone en el contenedor de la tabla: con el interruptor apagado mide su alto (y lo vuelve a medir al redimensionar) y
 * se lo dice a `FilasServicio`. Sin `ResizeObserver` no mide.
 */
@Directive({ selector: '[uiAjusteFilas]' })
export class AjusteFilas {
  private readonly filas = inject(FilasServicio);
  private readonly elemento = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  constructor() {
    effect((limpiar) => {
      if (!this.filas.ajustar() || typeof ResizeObserver === 'undefined') return;
      // IT-721: el alto del contenedor también cambia con lo que se muestra o se quita sobre la tabla (un aviso de
      // error al consultar). Si cada cambio de alto recalculara el tamaño, la consulta se repetiría sin fin. Por eso se
      // mide la primera vez y después solo cuando cambia el alto de la ventana.
      let altoDeVentana: number | null = null;
      const observador = new ResizeObserver(() => {
        const ventana = typeof window === 'undefined' ? 0 : window.innerHeight;
        if (altoDeVentana !== null && ventana === altoDeVentana) return;
        const alto = this.elemento.clientHeight;
        if (alto <= 0) return; // sin medida válida se sigue midiendo
        altoDeVentana = ventana;
        this.filas.ajustarA(alto);
      });
      observador.observe(this.elemento);
      limpiar(() => observador.disconnect());
    });
  }
}

/** El interruptor «Ver 50 filas»: el texto a la izquierda; en una fila de controles queda a la derecha. */
@Component({
  selector: 'ui-interruptor-filas',
  template: `
    <label class="interruptor-filas">
      <span>Ver 50 filas</span>
      <input
        type="checkbox"
        role="switch"
        data-ver-50
        [checked]="filas.ver50()"
        (change)="filas.ver50.set($any($event.target).checked)"
      />
    </label>
  `,
  styleUrl: './ajuste-filas.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InterruptorFilas {
  protected readonly filas = inject(FilasServicio);
}

/**
 * Cuando cambia el tamaño de página (interruptor o redimensionado), la pantalla vuelve a la página 1 y pide de nuevo.
 * Se llama en el constructor de la pantalla. El primer valor no dispara nada.
 */
export function recargarAlCambiarTamano(accion: () => void): void {
  const filas = inject(FilasServicio);
  let anterior = filas.tamano();
  effect(() => {
    const t = filas.tamano();
    if (t === anterior) return;
    anterior = t;
    untracked(accion);
  });
}
