import {
  CdkFixedSizeVirtualScroll,
  CdkVirtualForOf,
  CdkVirtualScrollViewport,
} from '@angular/cdk/scrolling';
import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  TemplateRef,
  computed,
  effect,
  input,
  model,
  output,
  signal,
  viewChild,
} from '@angular/core';
import {
  LucideArrowDown,
  LucideArrowUp,
  LucideArrowUpDown,
  LucideDynamicIcon,
} from '@lucide/angular';
import { Boton } from '../boton/boton';
import { EstadoVacio, VarianteEstadoVacio } from '../estado-vacio/estado-vacio';
import { Esqueleto } from '../esqueleto/esqueleto';
import { ALTO_FILA_BASE, altoDeFilaValido } from './alto-fila';

/** `texto` alineado a la izquierda; `codigo` en monoespaciada; `cifra` a la derecha con cifras tabulares. */
export type VarianteVacioTabla = VarianteEstadoVacio;
export type TipoColumna = 'texto' | 'codigo' | 'cifra';
export type ModoSeleccion = 'ninguna' | 'simple' | 'multiple';
export type DireccionOrden = 'ascendente' | 'descendente';
export type ClaveFila = string | number;

export interface ColumnaTabla<T> {
  /** Identifica la columna (y la propiedad de la fila que se muestra si no hay `valor`). */
  clave: string;
  /** Texto del encabezado. */
  encabezado: string;
  tipo?: TipoColumna;
  /** Peso del ancho de la columna entre las demás (fracciones). Por omisión 1. */
  peso?: number;
  /** Muestra un botón en el encabezado que pide ordenar por esta columna. */
  ordenable?: boolean;
  /** Valor ya formateado a mostrar. Sin él se usa `fila[clave]`. */
  valor?: (fila: T) => string | number | null | undefined;
  /** Plantilla de la celda, para contenido propio (por ejemplo, una insignia). */
  plantilla?: TemplateRef<{ $implicit: T }>;
}

export interface OrdenTabla {
  clave: string;
  direccion: DireccionOrden;
}

let siguiente = 0;

/** Con cuántas filas se mide el ancho de una columna de fechas: las de la página, no las de un archivo. */
const FILAS_QUE_SE_MIDEN = 200;
/** `2026-12-03`, `03/12/26`, `03/12/2026, 10:33` o `2026-12-03T10:33`: una fecha, con o sin hora. */
const FECHA_CON_O_SIN_HORA = /^\d{1,4}[-/.]\d{1,2}[-/.]\d{1,4}(?:[ ,T]+\d{1,2}:\d{2}(?::\d{2})?)?$/;

/**
 * Los caracteres de su valor más largo si todos los valores de la columna son fechas (con hora o sin ella); si no,
 * 0. Con `valor` propio: una columna de plantilla no se mide.
 */
function caracteresDeFecha<T>(columna: ColumnaTabla<T>, filas: readonly T[]): number {
  if (!columna.valor || filas.length === 0) return 0;
  let mayor = 0;
  let hayFecha = false;
  for (const fila of filas) {
    const texto = String(columna.valor(fila) ?? '').trim();
    if (texto === '') continue;
    if (!FECHA_CON_O_SIN_HORA.test(texto)) return 0;
    hayFecha = true;
    mayor = Math.max(mayor, texto.length);
  }
  return hayFecha ? mayor : 0;
}

/**
 * Tabla de datos (diseno-interfaz.md §4). No consulta datos: recibe `filas` y emite eventos
 * (`seleccion`, `orden`, `activar`); la paginación y el orden los resuelve la pantalla (IT-006 P3).
 *
 * - Columnas declarativas de tipo texto, código (monoespaciada) y cifra (derecha, cifras tabulares).
 * - Lista virtual del CDK: solo se dibujan las filas visibles, de `altoFila` px (50 a 62).
 * - Selección `simple` o `multiple` (con casilla nativa por fila y para todas).
 * - Estados: cargando (esqueleto) y vacío (siempre con su siguiente acción).
 * - Teclado: la tabla es una sola parada con Tab; flechas, Inicio, Fin y RePág/AvPág mueven la fila
 *   activa; Enter emite `activar`; Espacio selecciona.
 * - En pantallas angostas se desplaza en horizontal.
 *
 * Ejemplo: `<ui-tabla etiqueta="Existencias" [columnas]="columnas" [filas]="filas"
 *   [claveFila]="clave" seleccionable="multiple" [(seleccion)]="marcadas" [(orden)]="orden"
 *   accionVacio="Quitar filtros" (accionVacioElegida)="limpiar()" (activar)="abrir($event)" />`
 */
@Component({
  selector: 'ui-tabla',
  imports: [
    Boton,
    CdkFixedSizeVirtualScroll,
    CdkVirtualForOf,
    CdkVirtualScrollViewport,
    EstadoVacio,
    Esqueleto,
    LucideDynamicIcon,
    NgTemplateOutlet,
  ],
  templateUrl: './tabla.html',
  styleUrl: './tabla.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Tabla<T> {
  readonly columnas = input.required<readonly ColumnaTabla<T>[]>();
  readonly filas = input.required<readonly T[]>();
  /** Identificador estable de cada fila (para seleccionar y para que la lista no se reordene). */
  readonly claveFila = input.required<(fila: T) => ClaveFila>();
  /** Nombre accesible de la tabla. */
  readonly etiqueta = input.required<string>();
  readonly seleccionable = input<ModoSeleccion>('ninguna');
  /** Claves de las filas seleccionadas. */
  readonly seleccion = model<readonly ClaveFila[]>([]);
  /** Orden mostrado; la pantalla lo aplica a `filas`. */
  readonly orden = model<OrdenTabla | null>(null);
  readonly cargando = input(false);
  /** Al releer la misma consulta: con `cargando`, las filas que ya hay se quedan (y con ellas el foco). */
  readonly conservarFilas = input(false);
  /** Alto de fila en px (50 a 62). */
  readonly altoFila = input(ALTO_FILA_BASE);
  readonly tituloVacio = input('No hay nada que mostrar');
  readonly descripcionVacio = input<string | null>(null);
  readonly varianteVacio = input<VarianteEstadoVacio>('sin-datos');
  /** Texto del botón del estado vacío: la siguiente acción. */
  readonly accionVacio = input.required<string>();
  /** Cantidad de filas del esqueleto de carga. */
  readonly filasCarga = input(6);

  /** Enter sobre la fila activa, o doble clic en una fila. */
  readonly activar = output<T>();
  readonly accionVacioElegida = output<void>();

  protected readonly id = `ui-tabla-${siguiente++}`;
  protected readonly iconos = {
    ascendente: LucideArrowUp,
    descendente: LucideArrowDown,
    sinOrden: LucideArrowUpDown,
  };

  private readonly rejilla = viewChild.required<ElementRef<HTMLElement>>('rejilla');
  private readonly viewport = viewChild(CdkVirtualScrollViewport);
  protected readonly alto = computed(() => altoDeFilaValido(this.altoFila()));
  protected readonly hayFilas = computed(() => this.filas().length > 0);
  protected readonly mostrarFilas = computed(
    () => this.hayFilas() && (!this.cargando() || this.conservarFilas()),
  );
  protected readonly mostrarVacio = computed(() => !this.cargando() && !this.hayFilas());
  protected readonly multiple = computed(() => this.seleccionable() === 'multiple');
  protected readonly conSeleccion = computed(() => this.seleccionable() !== 'ninguna');
  protected readonly claves = computed(() => new Set(this.seleccion()));
  protected readonly total = computed(() => this.filas().length);

  /** Índice de la fila activa (la que mueven las flechas); -1 si nadie la ha tocado. */
  protected readonly activa = signal(-1);
  private readonly rango = signal({ start: 0, end: 0 });

  protected readonly plantilla = computed(() => {
    const filas = this.filas().slice(0, FILAS_QUE_SE_MIDEN);
    const columnas = this.columnas()
      .map((c) => {
        const caracteres = caracteresDeFecha(c, filas);
        // Una fecha con hora nunca se corta (IT-035, H2): su ancho mínimo es el de su valor más largo.
        const minimo = caracteres
          ? `max(calc(var(--space-12) * 2), calc(${caracteres}ch + var(--space-6) + 2px))`
          : 'calc(var(--space-12) * 2)';
        return `minmax(${minimo}, ${c.peso ?? 1}fr)`;
      })
      .join(' ');
    return this.multiple() ? `var(--space-12) ${columnas}` : columnas;
  });

  /** Estado de la casilla de «seleccionar todas». */
  protected readonly estadoTodas = computed<'ninguna' | 'algunas' | 'todas'>(() => {
    const marcadas = this.filas().filter((f) => this.claves().has(this.claveFila()(f))).length;
    if (marcadas === 0) return 'ninguna';
    return marcadas === this.filas().length ? 'todas' : 'algunas';
  });

  /** `aria-activedescendant` solo apunta a una fila que ya está dibujada. */
  protected readonly idActivo = computed(() => {
    const i = this.activa();
    const r = this.rango();
    return i >= r.start && i < r.end && i < this.total() ? this.idFila(i) : null;
  });

  constructor() {
    // La fila activa no puede quedar fuera si cambia la lista.
    effect(() => {
      const n = this.total();
      if (this.activa() >= n) this.activa.set(n - 1);
    });
    // Qué filas están dibujadas, para que aria-activedescendant no apunte a una que no existe.
    effect((limpiar) => {
      const v = this.viewport();
      if (!v) return;
      const suscripcion = v.renderedRangeStream.subscribe((r) => this.rango.set(r));
      limpiar(() => suscripcion.unsubscribe());
    });
  }

  /** Pone el foco en la tabla (no hace nada si no tiene filas). */
  enfocar(): void {
    this.rejilla().nativeElement.focus();
  }

  protected idFila(indice: number): string {
    return `${this.id}-fila-${indice}`;
  }

  protected pista = (_indice: number, fila: T): ClaveFila => this.claveFila()(fila);

  protected valorDe(fila: T, c: ColumnaTabla<T>): string {
    const v = c.valor ? c.valor(fila) : (fila as Record<string, unknown>)[c.clave];
    return v === null || v === undefined ? '' : String(v);
  }

  protected contexto(fila: T): { $implicit: T } {
    return { $implicit: fila };
  }

  protected estaSeleccionada(fila: T): boolean {
    return this.claves().has(this.claveFila()(fila));
  }

  protected ariaOrden(c: ColumnaTabla<T>): 'ascending' | 'descending' | 'none' | null {
    if (!c.ordenable) return null;
    const o = this.orden();
    if (o?.clave !== c.clave) return 'none';
    return o.direccion === 'ascendente' ? 'ascending' : 'descending';
  }

  protected iconoOrden(c: ColumnaTabla<T>) {
    const o = this.orden();
    if (o?.clave !== c.clave) return this.iconos.sinOrden;
    return this.iconos[o.direccion];
  }

  /** Primer clic: ascendente; segundo: descendente; tercero: sin orden. */
  protected alOrdenar(c: ColumnaTabla<T>): void {
    const o = this.orden();
    if (o?.clave !== c.clave) this.orden.set({ clave: c.clave, direccion: 'ascendente' });
    else if (o.direccion === 'ascendente')
      this.orden.set({ clave: c.clave, direccion: 'descendente' });
    else this.orden.set(null);
  }

  protected alAlternarFila(fila: T, marcada: boolean): void {
    const clave = this.claveFila()(fila);
    const otras = this.seleccion().filter((k) => k !== clave);
    this.seleccion.set(marcada ? [...otras, clave] : otras);
  }

  protected alAlternarTodas(marcar: boolean): void {
    this.seleccion.set(marcar ? this.filas().map((f) => this.claveFila()(f)) : []);
  }

  protected alEnfocar(): void {
    if (this.activa() < 0 && this.hayFilas()) this.activa.set(0);
  }

  /** Clic en una fila (delegado desde la tabla). Las casillas y botones se atienden solos. */
  protected alHacerClic(evento: Event): void {
    const fila = this.filaDe(evento.target);
    if (fila === null) return;
    this.activa.set(fila.indice);
    if (this.seleccionable() === 'simple') this.seleccionarSimple(fila.dato);
  }

  protected alHacerDobleClic(evento: Event): void {
    const fila = this.filaDe(evento.target);
    if (fila !== null) this.activar.emit(fila.dato);
  }

  protected alPulsarTecla(evento: KeyboardEvent): void {
    if (evento.target !== evento.currentTarget || !this.hayFilas()) return;
    const n = this.total();
    const pagina = Math.max(1, this.filasVisibles() - 1);
    const actual = Math.max(0, this.activa());
    let destino: number;
    switch (evento.key) {
      case 'ArrowDown':
        destino = Math.min(n - 1, this.activa() < 0 ? 0 : actual + 1);
        break;
      case 'ArrowUp':
        destino = Math.max(0, actual - 1);
        break;
      case 'Home':
        destino = 0;
        break;
      case 'End':
        destino = n - 1;
        break;
      case 'PageDown':
        destino = Math.min(n - 1, actual + pagina);
        break;
      case 'PageUp':
        destino = Math.max(0, actual - pagina);
        break;
      case 'Enter':
        if (this.activa() >= 0) {
          evento.preventDefault();
          this.activar.emit(this.filas()[this.activa()]);
        }
        return;
      case ' ':
        if (this.conSeleccion() && this.activa() >= 0) {
          evento.preventDefault();
          const fila = this.filas()[this.activa()];
          if (this.multiple()) this.alAlternarFila(fila, !this.estaSeleccionada(fila));
          else this.seleccionarSimple(fila);
        }
        return;
      default:
        return;
    }
    evento.preventDefault();
    this.activa.set(destino);
    this.asegurarVisible(destino);
  }

  private seleccionarSimple(fila: T): void {
    this.seleccion.set([this.claveFila()(fila)]);
  }

  private filaDe(destino: EventTarget | null): { indice: number; dato: T } | null {
    const el = destino as HTMLElement | null;
    if (!el || el.closest('input, button')) return null;
    const celda = el.closest<HTMLElement>('[data-indice]');
    if (!celda) return null;
    const indice = Number(celda.dataset['indice']);
    return { indice, dato: this.filas()[indice] };
  }

  private filasVisibles(): number {
    const v = this.viewport();
    return v ? Math.floor(v.getViewportSize() / this.alto()) : 0;
  }

  /** Desplaza la lista lo mínimo para que la fila quede completa a la vista. */
  private asegurarVisible(indice: number): void {
    const v = this.viewport();
    if (!v) return;
    const arriba = indice * this.alto();
    const tam = v.getViewportSize();
    const desplazamiento = v.measureScrollOffset('top');
    if (arriba < desplazamiento) v.scrollToOffset(arriba);
    else if (arriba + this.alto() > desplazamiento + tam) {
      v.scrollToOffset(arriba + this.alto() - tam);
    }
  }
}
