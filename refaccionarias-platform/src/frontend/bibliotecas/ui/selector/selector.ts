import { CdkConnectedOverlay, CdkOverlayOrigin, ConnectedPosition } from '@angular/cdk/overlay';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterRenderEffect,
  computed,
  inject,
  input,
  model,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { LucideChevronDown, LucideDynamicIcon } from '@lucide/angular';

export interface OpcionSelector<T = string> {
  readonly valor: T;
  readonly etiqueta: string;
  readonly deshabilitada?: boolean;
}

let siguiente = 0;

const POSICIONES: ConnectedPosition[] = [
  { originX: 'start', originY: 'bottom', overlayX: 'start', overlayY: 'top' },
  { originX: 'start', originY: 'top', overlayX: 'start', overlayY: 'bottom' },
];

const ESPERA_ESCRITURA = 600;

function normalizar(texto: string): string {
  return texto.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();
}

/**
 * Selector (diseno-interfaz.md §4): lista desplegable simple o con búsqueda, sobre el overlay del
 * CDK. Sigue el patrón WAI-ARIA de combobox con listbox: el foco se queda en el control y la
 * opción activa se anuncia con `aria-activedescendant`.
 *
 * - `[(valor)]` es el valor de la opción elegida (`null` si no hay). Las opciones llevan
 *   `valor`, `etiqueta` y, si se quiere, `deshabilitada`.
 * - Simple: Flecha abajo o Alt+Flecha abajo abren; Flecha arriba y abajo mueven; Inicio y Fin van
 *   al principio y al final; Enter (o Espacio) elige; Esc cierra sin cambiar; escribir salta a la
 *   opción que empieza con lo escrito.
 * - `buscable`: el control es un campo de texto; escribir filtra las opciones (sin importar
 *   mayúsculas ni acentos). Las mismas teclas, salvo que Espacio escribe.
 * - Etiqueta arriba, error debajo (dice cómo corregirlo) y deshabilitado, como el campo.
 *
 * Ejemplo: `<ui-selector etiqueta="Almacén" [opciones]="almacenes" [(valor)]="almacen"
 *   buscable error="Elige un almacén para continuar." />`
 */
@Component({
  selector: 'ui-selector',
  imports: [CdkConnectedOverlay, CdkOverlayOrigin, LucideDynamicIcon],
  templateUrl: './selector.html',
  styleUrl: './selector.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Selector<T = string> {
  readonly etiqueta = input.required<string>();
  readonly opciones = input.required<readonly OpcionSelector<T>[]>();
  readonly valor = model<T | null>(null);
  /** Texto del control cuando no hay nada elegido. */
  readonly marcador = input('Elige una opción');
  /** Con búsqueda: el control es un campo de texto que filtra las opciones. */
  readonly buscable = input(false);
  /** Mensaje de error; vacío o ausente significa sin error. */
  readonly error = input<string | null>(null);
  readonly deshabilitado = input(false);
  /** Texto de la lista cuando el filtro no encuentra nada. */
  readonly textoSinResultados = input('Sin coincidencias');
  /**
   * Con búsqueda: si filtra aquí las opciones por su etiqueta. Apagado, quien lo usa busca (p. ej. en el servidor, por
   * nombre, teléfono o identificador) con lo que avisa `escribe` y cambia las opciones (diseño 2026-12).
   */
  readonly filtrarLocal = input(true);
  /** Con búsqueda: el texto escrito, cada vez que cambia. */
  readonly escribe = output<string>();

  private readonly numero = siguiente++;
  protected readonly idEtiqueta = `ui-selector-etiqueta-${this.numero}`;
  protected readonly idControl = `ui-selector-control-${this.numero}`;
  protected readonly idLista = `ui-selector-lista-${this.numero}`;
  protected readonly idError = `ui-selector-error-${this.numero}`;
  protected readonly icono = LucideChevronDown;
  protected readonly posiciones = POSICIONES;

  protected readonly abierto = signal(false);
  protected readonly consulta = signal('');
  protected readonly editando = signal(false);
  protected readonly indiceActivo = signal(-1);
  protected readonly ancho = signal(0);

  private readonly control = viewChild<ElementRef<HTMLElement>>('control');
  private readonly origen = viewChild<ElementRef<HTMLElement>>('origen');
  private escrito = '';
  private temporizador: ReturnType<typeof setTimeout> | null = null;

  protected readonly hayError = computed(() => !!this.error());
  protected readonly opcionElegida = computed(
    () => this.opciones().find((o) => o.valor === this.valor()) ?? null,
  );
  /** Texto que muestra el control: lo que se escribe, o la etiqueta de lo elegido. */
  protected readonly textoControl = computed(() =>
    this.buscable() && this.editando() ? this.consulta() : (this.opcionElegida()?.etiqueta ?? ''),
  );
  protected readonly visibles = computed(() => {
    const todas = this.opciones();
    const q =
      this.buscable() && this.editando() && this.filtrarLocal()
        ? normalizar(this.consulta().trim())
        : '';
    return q ? todas.filter((o) => normalizar(o.etiqueta).includes(q)) : todas;
  });
  protected readonly idActivo = computed(() =>
    this.abierto() && this.indiceActivo() >= 0 ? this.idOpcion(this.indiceActivo()) : null,
  );

  constructor() {
    inject(DestroyRef).onDestroy(() => this.limpiarEscritura());
    // Mantiene a la vista la opción activa al moverse con el teclado.
    afterRenderEffect(() => {
      const id = this.idActivo();
      if (id) document.getElementById(id)?.scrollIntoView?.({ block: 'nearest' });
    });
  }

  protected idOpcion(indice: number): string {
    return `ui-selector-${this.numero}-opcion-${indice}`;
  }

  protected esElegida(o: OpcionSelector<T>): boolean {
    return o.valor === this.valor();
  }

  protected alternar(): void {
    if (this.deshabilitado()) return;
    if (this.abierto()) this.cerrar();
    else this.abrir();
  }

  protected abrir(): void {
    if (this.deshabilitado() || this.abierto()) return;
    this.ancho.set(this.origen()?.nativeElement.getBoundingClientRect().width ?? 0);
    const elegida = this.visibles().findIndex((o) => this.esElegida(o) && !o.deshabilitada);
    this.indiceActivo.set(elegida >= 0 ? elegida : this.primera());
    this.abierto.set(true);
  }

  protected cerrar(): void {
    if (!this.abierto()) return;
    const habiaTexto = this.editando() && this.consulta() !== '';
    this.abierto.set(false);
    this.editando.set(false);
    this.consulta.set('');
    // Lo escrito se descarta al cerrar: quien busca fuera también vuelve a empezar.
    if (habiaTexto) this.escribe.emit('');
    this.indiceActivo.set(-1);
  }

  protected elegir(indice: number): void {
    const o = this.visibles()[indice];
    if (!o || o.deshabilitada) return;
    this.valor.set(o.valor);
    this.cerrar();
    this.control()?.nativeElement.focus();
  }

  protected alClicFuera(evento: MouseEvent): void {
    if (!this.origen()?.nativeElement.contains(evento.target as Node)) this.cerrar();
  }

  /** Con búsqueda: al entrar se marca lo escrito, para que teclear lo reemplace (p. ej. «Todos los clientes»). */
  protected seleccionarTexto(evento: Event): void {
    (evento.target as HTMLInputElement).select();
  }

  protected alEscribir(evento: Event): void {
    this.consulta.set((evento.target as HTMLInputElement).value);
    this.editando.set(true);
    this.escribe.emit(this.consulta());
    if (!this.abierto()) this.abrir();
    this.indiceActivo.set(this.primera());
  }

  protected alPulsar(evento: KeyboardEvent): void {
    if (this.deshabilitado()) return;
    const tecla = evento.key;
    const abierto = this.abierto();
    switch (tecla) {
      case 'ArrowDown':
        evento.preventDefault();
        if (!abierto) this.abrir();
        else if (!evento.altKey) this.mover(1);
        return;
      case 'ArrowUp':
        evento.preventDefault();
        if (!abierto) this.abrir();
        else if (evento.altKey) this.elegir(this.indiceActivo());
        else this.mover(-1);
        return;
      case 'Home':
        if (this.buscable() && !abierto) return;
        evento.preventDefault();
        if (!abierto) this.abrir();
        this.indiceActivo.set(this.primera());
        return;
      case 'End':
        if (this.buscable() && !abierto) return;
        evento.preventDefault();
        if (!abierto) this.abrir();
        this.indiceActivo.set(this.ultima());
        return;
      case 'Enter':
        if (abierto) {
          evento.preventDefault();
          this.elegir(this.indiceActivo());
        } else if (!this.buscable()) {
          evento.preventDefault();
          this.abrir();
        }
        return;
      case ' ':
        if (this.buscable()) return;
        evento.preventDefault();
        if (abierto) this.elegir(this.indiceActivo());
        else this.abrir();
        return;
      case 'Escape':
        if (abierto) {
          evento.preventDefault();
          evento.stopPropagation();
          this.cerrar();
        }
        return;
      case 'Tab':
        this.cerrar();
        return;
      default:
        if (!this.buscable() && tecla.length === 1 && !evento.ctrlKey && !evento.metaKey) {
          evento.preventDefault();
          this.saltarA(tecla);
        }
    }
  }

  /** Escribir para saltar (selector simple): acumula teclas un instante y busca por prefijo. */
  private saltarA(tecla: string): void {
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    this.escrito += normalizar(tecla);
    // La misma letra repetida recorre las opciones con esa inicial.
    const recorre =
      this.escrito.length > 1 && [...this.escrito].every((c) => c === this.escrito[0]);
    if (recorre) this.escrito = this.escrito[0];
    this.temporizador = setTimeout(() => this.limpiarEscritura(), ESPERA_ESCRITURA);
    if (!this.abierto()) this.abrir();
    const lista = this.visibles();
    // Una sola letra repetida avanza a la siguiente opción con esa inicial.
    const desde =
      this.escrito.length === 1 ? this.indiceActivo() + 1 : Math.max(0, this.indiceActivo());
    for (let i = 0; i < lista.length; i++) {
      const j = (desde + i) % lista.length;
      if (!lista[j].deshabilitada && normalizar(lista[j].etiqueta).startsWith(this.escrito)) {
        this.indiceActivo.set(j);
        return;
      }
    }
  }

  private limpiarEscritura(): void {
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    this.temporizador = null;
    this.escrito = '';
  }

  private mover(paso: 1 | -1): void {
    const lista = this.visibles();
    const n = lista.length;
    for (let i = 1; i <= n; i++) {
      const j = (this.indiceActivo() + paso * i + n * i) % n;
      if (!lista[j].deshabilitada) {
        this.indiceActivo.set(j);
        return;
      }
    }
  }

  private primera(): number {
    return this.visibles().findIndex((o) => !o.deshabilitada);
  }

  private ultima(): number {
    return this.visibles()
      .map((o) => !o.deshabilitada)
      .lastIndexOf(true);
  }
}
