import { DOCUMENT, NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  TemplateRef,
  computed,
  effect,
  inject,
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
  /**
   * Ancho mínimo en múltiplos de `--space-12` (por omisión 2; 4 para la columna `acciones`, que si no corta sus botones en celular). Para celdas de plantilla que no deben cortarse, como
   * dos insignias juntas (diseño 2026-12).
   */
  minimo?: number;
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
 * D11 (IT-871): el mínimo de una columna también sale de su encabezado y, en las de cifras, de su valor más largo, para
 * que ninguno se corte con «…». Las cuentas van en `ch` del cuerpo; para decidir si superan el mínimo de siempre se
 * estima con `PX_POR_CH` y `--space-12` (48 px): si no lo superan, la columna conserva su mínimo de hoy.
 */
const PX_POR_CH = 8;
const PX_SPACE_12 = 48;
/** Relleno de la celda (2 × `--space-2`) más un margen: lo que se suma a los caracteres. */
const PX_RELLENO = 18;
/** Una mayúscula del encabezado, con su espaciado, mide más que un `ch` del cuerpo (medido en Chrome: hasta ~1.1). */
const ANCHO_DE_MAYUSCULA = 1.15;
/** Ancho del icono de orden y su separación, en `ch`. */
const CH_ICONO_DE_ORDEN = 3;
/** Un encabezado más largo que esto, con varias palabras, va en dos líneas en lugar de reservar todo su ancho. */
export const TOPE_DE_ENCABEZADO_EN_UNA_LINEA = 18;

/** Caracteres de la línea más larga del encabezado: entero, o partido en dos líneas por la palabra más al centro. */
export function caracteresDeEncabezado(texto: string): number {
  const t = texto.trim();
  if (t.length <= TOPE_DE_ENCABEZADO_EN_UNA_LINEA || !t.includes(' ')) return t.length;
  let mejor = t.length;
  for (let i = t.indexOf(' '); i >= 0; i = t.indexOf(' ', i + 1))
    mejor = Math.min(mejor, Math.max(i, t.length - i - 1));
  return mejor;
}

/** Caracteres del valor más largo de una columna de cifras con `valor` (las primeras filas); 0 en las demás. */
function caracteresDeCifra<T>(columna: ColumnaTabla<T>, filas: readonly T[]): number {
  if (columna.tipo !== 'cifra' || !columna.valor) return 0;
  let mayor = 0;
  for (const fila of filas)
    mayor = Math.max(mayor, String(columna.valor(fila) ?? '').trim().length);
  return mayor;
}

/**
 * Tabla de datos (diseno-interfaz.md §4). No consulta datos: recibe `filas` y emite eventos
 * (`seleccion`, `orden`, `activar`); la paginación y el orden los resuelve la pantalla (IT-006 P3).
 *
 * - Columnas declarativas de tipo texto, código (monoespaciada) y cifra (derecha, cifras tabulares).
 * - Lista virtual del CDK: solo se dibujan las filas visibles, de `altoFila` px (50 a 62).
 * - Selección `simple` o `multiple` (con casilla nativa por fila y para todas).
 * - Estados: cargando (esqueleto) y vacío (siempre con su siguiente acción).
 * - Fila activa por clave (IT-747): un clic o las flechas la dejan marcada, con o sin selección y con o sin foco,
 *   y se queda al reordenar, filtrar o paginar mientras el registro siga en `filas`.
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
  imports: [Boton, EstadoVacio, Esqueleto, LucideDynamicIcon, NgTemplateOutlet],
  templateUrl: './tabla.html',
  styleUrl: './tabla.css',
  host: { '[class.ajustar]': 'ajustar()', '[class.desplazar]': 'desplazar()' },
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
  /**
   * Interruptor «Ver 50 filas» apagado (DEC-255): la tarjeta llena el alto libre y las filas se reparten el sobrante.
   * Apagado por omisión: la tarjeta mide lo que miden sus filas.
   */
  readonly ajustar = input(false);
  /**
   * Diseño 2026-12: la tarjeta llena el alto que le da su contenedor y las filas se desplazan dentro, con el encabezado de
   * columnas fijo y desplazamiento horizontal propio. Las filas conservan su alto (no se reparten el sobrante).
   */
  readonly desplazar = input(false);
  /** Alto de fila en px (32 a 62; 36 por omisión). */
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
  private readonly documento = inject(DOCUMENT);
  protected readonly alto = computed(() => altoDeFilaValido(this.altoFila()));
  /**
   * Con «Ver 50 filas» apagado las filas se reparten el sobrante, que con la página llena es menor que una fila; el tope
   * impide que pocas filas se estiren (IT-500).
   */
  protected readonly altoMaximo = computed(() => Math.round(this.alto() * 1.25));
  protected readonly hayFilas = computed(() => this.filas().length > 0);
  protected readonly mostrarFilas = computed(
    () => this.hayFilas() && (!this.cargando() || this.conservarFilas()),
  );
  protected readonly mostrarVacio = computed(() => !this.cargando() && !this.hayFilas());
  protected readonly multiple = computed(() => this.seleccionable() === 'multiple');
  protected readonly conSeleccion = computed(() => this.seleccionable() !== 'ninguna');
  protected readonly claves = computed(() => new Set(this.seleccion()));
  protected readonly total = computed(() => this.filas().length);

  /**
   * Clave de la fila activa (IT-747): el registro, no su posición. Sobrevive a un re-render, un orden o una página
   * mientras siga en `filas`; si deja de estar (y no se está releyendo), se limpia.
   */
  protected readonly claveActiva = signal<ClaveFila | null>(null);
  /** Posición actual de la fila activa (la que mueven las flechas); -1 si nadie la ha tocado o ya no está. */
  protected readonly activa = computed(() => {
    const clave = this.claveActiva();
    if (clave === null) return -1;
    const de = this.claveFila();
    return this.filas().findIndex((f) => de(f) === clave);
  });

  protected readonly plantilla = computed(() => {
    const filas = this.filas().slice(0, FILAS_QUE_SE_MIDEN);
    const columnas = this.columnas()
      .map((c) => {
        const caracteres = caracteresDeFecha(c, filas);
        const base = c.minimo ?? (c.clave === 'acciones' ? 4 : 2);
        // Una fecha con hora nunca se corta (IT-035, H2): su ancho mínimo es el de su valor más largo.
        let minimo = caracteres
          ? `max(calc(var(--space-12) * 2), calc(${caracteres}ch + var(--space-6) + 2px))`
          : `calc(var(--space-12) * ${base})`;
        const pxBase = caracteres
          ? Math.max(2 * PX_SPACE_12, caracteres * PX_POR_CH + 26)
          : base * PX_SPACE_12;
        // D11: ni el encabezado ni el importe más largo se cortan; solo se agregan si piden más que el mínimo.
        const extra: string[] = [];
        const letras = caracteresDeEncabezado(c.encabezado);
        const icono = c.ordenable ? CH_ICONO_DE_ORDEN : 0;
        if ((letras + icono) * PX_POR_CH + PX_RELLENO > pxBase)
          extra.push(
            `calc(${Math.ceil(letras * ANCHO_DE_MAYUSCULA) + icono}ch + var(--space-4) + 2px)`,
          );
        const cifra = caracteresDeCifra(c, filas);
        if (cifra * PX_POR_CH + PX_RELLENO > pxBase)
          extra.push(`calc(${cifra}ch + var(--space-4) + 2px)`);
        if (extra.length)
          minimo = `max(${caracteres ? minimo.slice(4, -1) : minimo}, ${extra.join(', ')})`;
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

  /** `aria-activedescendant` apunta a la fila activa (todas las filas están dibujadas, sin lista virtual: DEC-255). */
  protected readonly idActivo = computed(() => {
    const i = this.activa();
    return i >= 0 && i < this.total() ? this.idFila(i) : null;
  });

  constructor() {
    // Un registro que ya no está en la lista deja de ser el activo. Mientras se relee sin conservar filas la lista
    // llega vacía un instante: la clave se guarda para cuando vuelvan.
    effect(() => {
      if (this.claveActiva() !== null && this.activa() < 0 && !this.cargando()) {
        this.claveActiva.set(null);
      }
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
    if (this.activa() < 0 && this.hayFilas()) this.activarEn(0);
  }

  /** Clic en una fila (delegado desde la tabla). Las casillas y botones se atienden solos. */
  protected alHacerClic(evento: Event): void {
    const fila = this.filaDe(evento.target);
    if (fila === null) return;
    this.activarEn(fila.indice);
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
    this.activarEn(destino);
    this.asegurarVisible(destino);
  }

  private activarEn(indice: number): void {
    const fila = this.filas()[indice];
    if (fila !== undefined) this.claveActiva.set(this.claveFila()(fila));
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

  /** Cuántas filas son «una página» para RePág y AvPág: las que caben en la ventana (la página es la que se desplaza). */
  private filasVisibles(): number {
    const ventana = this.documento.defaultView?.innerHeight ?? 0;
    return Math.floor(ventana / this.alto());
  }

  /** Desplaza la página lo mínimo para que la fila activa quede completa a la vista. */
  private asegurarVisible(indice: number): void {
    const fila = this.rejilla().nativeElement.querySelector<HTMLElement>(
      `[data-indice="${indice}"]`,
    );
    fila?.scrollIntoView?.({ block: 'nearest' });
  }
}
