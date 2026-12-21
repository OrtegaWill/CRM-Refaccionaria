import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  linkedSignal,
  output,
} from '@angular/core';
import type { ColumnaDeReporte, FilaDeReporte } from '@nucleo/reportes';
import { formatearValor } from './formato';

/** Las columnas que abren el documento que origina la fila, si el usuario puede verlo (SPEC-REP-001 §6.1 punto 6). */
export const COLUMNAS_CON_ENLACE: ReadonlySet<string> = new Set(['folio', 'folioVenta']);

/**
 * IT-756: la clave estable de una fila para recordar cuál es la activa. Función pura: el `documentoId` si la fila lo trae; si no,
 * los valores de sus columnas, en el orden de las columnas, unidos por un separador que no sale en los datos. Nunca la posición.
 */
export function claveDeFila(f: FilaDeReporte, columnas: readonly ColumnaDeReporte[]): string {
  if (f.documentoId) return `doc:${f.documentoId}`;
  return 'val:' + columnas.map((c) => JSON.stringify(f[c.clave] ?? null)).join('\u001f');
}

const ES_NEGATIVO = (tipo: string, v: unknown) =>
  ['importe', 'costo', 'cantidad', 'porcentaje', 'entero'].includes(tipo) && Number(v) < 0;

/**
 * Tabla de un reporte (SPEC-REP-001 §6.1 punto 6). Las columnas, las filas y los totales son los del servidor: **no suma ni
 * redondea nada** (criterio 1). Se desplaza la tabla y no la página: encabezado y primera columna a la vista, y la fila de
 * totales fija al pie. Teclado: una sola parada con Tab en las filas; flechas, Inicio, Fin, Enter para abrir el documento y
 * RePág/AvPág para cambiar de página.
 */
@Component({
  selector: 'app-tabla-reporte',
  template: `
    <div
      class="visor"
      role="region"
      tabindex="0"
      [attr.aria-label]="etiqueta() + ', tabla desplazable'"
      [class.atenuada]="atenuada()"
    >
      <table [attr.aria-busy]="cargando() ? 'true' : null" [attr.aria-rowcount]="total() + 1">
        <caption class="solo-lectores">
          {{
            etiqueta()
          }}
        </caption>
        <thead>
          <tr aria-rowindex="1">
            @for (c of columnas(); track c.clave) {
              <th scope="col" [attr.data-tipo]="c.tipo" [attr.aria-sort]="ariaOrden(c.clave)">
                <button type="button" class="orden" (click)="ordenar.emit(c.clave)">
                  {{ c.titulo }}<span aria-hidden="true">{{ flecha(c.clave) }}</span>
                </button>
              </th>
            }
          </tr>
        </thead>
        <tbody>
          @for (f of filas(); track $index) {
            <tr
              [tabindex]="$index === indiceActivo() ? 0 : -1"
              [class.activa]="$index === indiceActivo() && claveActiva() !== null"
              [attr.aria-current]="
                $index === indiceActivo() && claveActiva() !== null ? 'true' : null
              "
              [attr.data-fila]="$index"
              [attr.aria-rowindex]="indice($index)"
              (keydown)="alPulsar($event)"
              (focus)="activar(f)"
              (click)="activar(f)"
              (dblclick)="abrirFila(f)"
            >
              @for (c of columnas(); track c.clave) {
                <td
                  [attr.data-tipo]="c.tipo"
                  [attr.data-negativo]="negativo(c, f) ? '' : null"
                  [attr.data-clave]="c.clave"
                >
                  @if (esEnlace(c, f)) {
                    <button
                      type="button"
                      class="enlace"
                      tabindex="-1"
                      [attr.aria-label]="'Abrir el documento ' + texto(c, f)"
                      (click)="abrir.emit(f)"
                    >
                      {{ texto(c, f) }}
                    </button>
                  } @else {
                    {{ texto(c, f) }}
                  }
                </td>
              }
            </tr>
          }
          @if (conRedondeo()) {
            <tr class="redondeo" data-redondeo>
              @for (c of columnas(); track c.clave; let i = $index) {
                <td [attr.data-tipo]="c.tipo">
                  @if (i === 0) {
                    Ajuste por redondeo
                  } @else if (c.clave === columnaDeRedondeo()) {
                    {{ formato('importe', redondeo()) }}
                  }
                </td>
              }
            </tr>
          }
        </tbody>
        <tfoot>
          <tr data-totales>
            @for (c of columnas(); track c.clave; let i = $index) {
              <td [attr.data-tipo]="c.tipo" [attr.data-clave]="c.clave">
                @if (i === 0) {
                  Total de los {{ total() }} registros
                } @else if (tieneTotal(c.clave)) {
                  {{ formato(c.tipo, totales()[c.clave]) }}
                }
              </td>
            }
          </tr>
        </tfoot>
      </table>
    </div>
  `,
  styleUrl: './tabla-reporte.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TablaReporte {
  readonly etiqueta = input.required<string>();
  readonly columnas = input.required<readonly ColumnaDeReporte[]>();
  readonly filas = input.required<readonly FilaDeReporte[]>();
  /** Los totales del servidor, de todo el filtro. */
  readonly totales = input.required<Readonly<Record<string, unknown>>>();
  /** «N registros» del servidor (`total`). */
  readonly total = input.required<number>();
  /** Página y tamaño del servidor: dan el número de fila dentro de todo el resultado. */
  readonly paginaActual = input(1);
  readonly tamano = input(0);
  /** Orden aplicado: `clave` o `-clave`. */
  readonly orden = input<string | null>(null);
  readonly cargando = input(false);
  readonly atenuada = input(false);
  /** ¿Puede el usuario abrir el documento de origen? */
  readonly puedeAbrir = input(false);

  readonly ordenar = output<string>();
  readonly abrir = output<FilaDeReporte>();
  /** -1 o 1: RePág y AvPág. */
  readonly pagina = output<-1 | 1>();

  /**
   * IT-756: la fila activa se guarda por clave del registro (`claveDeFila`), nunca por índice. Sobrevive a reordenar, cambiar de
   * página y recargar mientras el registro siga en `filas`; si desaparece se limpia y no reaparece sola.
   */
  protected readonly claveActiva = linkedSignal<
    { filas: readonly FilaDeReporte[]; columnas: readonly ColumnaDeReporte[] },
    string | null
  >({
    source: () => ({ filas: this.filas(), columnas: this.columnas() }),
    computation: (fuente, anterior) => {
      const k = anterior?.value ?? null;
      return k !== null && fuente.filas.some((f) => claveDeFila(f, fuente.columnas) === k)
        ? k
        : null;
    },
  });
  /** Posición de la fila activa (derivada); sin activa, la primera es la parada de Tab. */
  protected readonly indiceActivo = computed(() => {
    const k = this.claveActiva();
    if (k === null) return 0;
    const cs = this.columnas();
    const i = this.filas().findIndex((f) => claveDeFila(f, cs) === k);
    return i < 0 ? 0 : i;
  });

  protected activar(f: FilaDeReporte): void {
    this.claveActiva.set(claveDeFila(f, this.columnas()));
  }

  /** `aria-rowindex` cuenta el encabezado como fila 1; la primera de datos de la página 1 es la 2. */
  protected indice(i: number): number {
    return (Math.max(this.paginaActual(), 1) - 1) * this.tamano() + i + 2;
  }

  protected readonly redondeo = computed(() => this.totales()['redondeo']);
  /** Solo si el servidor lo manda y no es cero. */
  protected readonly conRedondeo = computed(() => {
    const r = this.redondeo();
    return r !== undefined && r !== null && Number(r) !== 0;
  });
  protected readonly columnaDeRedondeo = computed(() => {
    const cs = this.columnas();
    return (
      cs.find((c) => c.clave === 'ventaNeta' || c.clave === 'neto')?.clave ??
      cs.find((c) => c.tipo === 'importe')?.clave ??
      null
    );
  });

  protected formato = formatearValor;
  protected texto = (c: ColumnaDeReporte, f: FilaDeReporte) => formatearValor(c.tipo, f[c.clave]);
  protected negativo = (c: ColumnaDeReporte, f: FilaDeReporte) => ES_NEGATIVO(c.tipo, f[c.clave]);
  /** El servidor mandó la clave (aunque sea nula: se escribe «—»). */
  protected tieneTotal = (clave: string) => this.totales()[clave] !== undefined;

  protected esEnlace(c: ColumnaDeReporte, f: FilaDeReporte): boolean {
    return this.puedeAbrir() && COLUMNAS_CON_ENLACE.has(c.clave) && !!f.documentoId && !!f[c.clave];
  }

  protected ariaOrden(clave: string): 'ascending' | 'descending' | 'none' {
    const o = this.orden();
    if (!o) return 'none';
    if (o === clave) return 'ascending';
    return o === `-${clave}` ? 'descending' : 'none';
  }

  protected flecha(clave: string): string {
    const a = this.ariaOrden(clave);
    return a === 'ascending' ? ' ▲' : a === 'descending' ? ' ▼' : '';
  }

  protected abrirFila(f: FilaDeReporte): void {
    if (this.puedeAbrir() && f.documentoId) this.abrir.emit(f);
  }

  protected alPulsar(e: KeyboardEvent): void {
    const n = this.filas().length;
    if (n === 0) return;
    const actual = this.indiceActivo();
    const destino = {
      ArrowDown: Math.min(n - 1, actual + 1),
      ArrowUp: Math.max(0, actual - 1),
      Home: 0,
      End: n - 1,
    }[e.key];
    if (destino !== undefined) {
      e.preventDefault();
      this.activar(this.filas()[destino]);
      (e.currentTarget as HTMLElement)
        .closest('tbody')
        ?.querySelector<HTMLElement>(`tr[data-fila="${destino}"]`)
        ?.focus();
    } else if (e.key === 'Enter') {
      e.preventDefault();
      this.abrirFila(this.filas()[this.indiceActivo()]);
    } else if (e.key === 'PageDown' || e.key === 'PageUp') {
      e.preventDefault();
      this.pagina.emit(e.key === 'PageDown' ? 1 : -1);
    }
  }
}
