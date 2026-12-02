import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  input,
  model,
  output,
  viewChild,
} from '@angular/core';
import { LucideDynamicIcon, LucideSearch, LucideX } from '@lucide/angular';
import { Boton } from '../boton/boton';
import { Tecla } from '../tecla/tecla';

export type TamanoBusqueda = 'principal' | 'lista';

let siguiente = 0;

/**
 * Búsqueda (diseno-interfaz.md §4 y §5): principal (52 px) para el mostrador y de lista (34 px).
 * Solo captura el texto: la normalización de códigos y la tolerancia a errores de captura son del
 * servidor, no de este componente.
 *
 * - `buscar` emite el texto cuando el usuario deja de escribir `retardo` milisegundos (0 emite en
 *   cada pulsación), y al limpiar. No emite dos veces el mismo texto seguido.
 * - `accion` emite el texto con Enter y cancela el retardo pendiente. La pantalla decide qué hace
 *   (por ejemplo, actuar sobre el primer resultado). El escáner de código de barras termina con
 *   Enter y entra por aquí.
 * - `atajo` es solo el rótulo de la tecla; el atajo lo registra quien use el componente.
 * - `enfocar()` pasa el foco al campo.
 *
 * Ejemplo: `<ui-busqueda etiqueta="Buscar en la lista" atajo="F2" [(valor)]="texto"
 *   (buscar)="consultar($event)" (accion)="agregarPrimero($event)" />`
 */
@Component({
  selector: 'ui-busqueda',
  imports: [Boton, LucideDynamicIcon, Tecla],
  templateUrl: './busqueda.html',
  styleUrl: './busqueda.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[attr.data-tamano]': 'tamano()' },
})
export class Busqueda {
  /** Nombre accesible del campo (no se ve; el icono y el marcador lo acompañan). */
  readonly etiqueta = input.required<string>();
  readonly tamano = input<TamanoBusqueda>('lista');
  readonly valor = model('');
  readonly marcador = input('');
  /** Rótulo de la tecla de atajo, por ejemplo «F2». */
  readonly atajo = input<string | null>(null);
  /** Milisegundos sin escribir antes de emitir `buscar`. */
  readonly retardo = input(250);
  readonly deshabilitado = input(false);

  readonly buscar = output<string>();
  readonly accion = output<string>();

  protected readonly id = `ui-busqueda-${siguiente++}`;
  protected readonly iconoBuscar = LucideSearch;
  protected readonly iconoLimpiar = LucideX;

  private readonly campo = viewChild.required<ElementRef<HTMLInputElement>>('campo');
  private temporizador: ReturnType<typeof setTimeout> | null = null;
  private ultimoEmitido: string | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.cancelar());
  }

  enfocar(): void {
    this.campo().nativeElement.focus();
  }

  protected alEscribir(evento: Event): void {
    const texto = (evento.target as HTMLInputElement).value;
    this.valor.set(texto);
    this.cancelar();
    const espera = this.retardo();
    if (espera <= 0) {
      this.emitir(texto);
    } else {
      this.temporizador = setTimeout(() => {
        this.temporizador = null;
        this.emitir(texto);
      }, espera);
    }
  }

  protected alPulsarEnter(evento: Event): void {
    evento.preventDefault();
    this.cancelar();
    // Lo que se acaba de actuar con Enter cuenta como emitido: borrar hasta el texto anterior vuelve a buscar.
    this.ultimoEmitido = this.valor();
    this.accion.emit(this.valor());
  }

  protected limpiar(): void {
    this.cancelar();
    this.valor.set('');
    this.emitir('');
    this.enfocar();
  }

  private emitir(texto: string): void {
    if (texto === this.ultimoEmitido) return;
    this.ultimoEmitido = texto;
    this.buscar.emit(texto);
  }

  private cancelar(): void {
    if (this.temporizador !== null) {
      clearTimeout(this.temporizador);
      this.temporizador = null;
    }
  }
}
