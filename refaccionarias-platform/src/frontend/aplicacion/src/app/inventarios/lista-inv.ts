import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { Router } from '@angular/router';
import type { ErrorDeApi, ResultadoApi } from '@nucleo/inventarios';
import { Aviso, Boton, EstadoVacio } from '@ui';
import { ColumnaTabla, Tabla } from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';

export const TAMANO_DE_PAGINA = 50;

let siguiente = 0;

/**
 * Lista paginada de INV (IT-030): título, filtros proyectados, tabla de datos con sus estados (cargando, vacío, error)
 * y pie de paginación. La pantalla pasa cómo pedir una página (`consulta`) y una `revision` que cambia cuando cambian
 * sus filtros: entonces vuelve a la página 1. `habilitada` en falso (falta un filtro obligatorio) dice por qué en lugar
 * de pedir. Un error se dice como error, nunca como lista vacía. Ninguna lista de INV edita nada desde la tabla
 * (regla dura 5): las acciones las proyecta la pantalla.
 */
@Component({
  selector: 'app-lista-inv',
  imports: [Aviso, Boton, EstadoVacio, PiePaginacion, Tabla],
  template: `
    <section class="pagina" [attr.aria-labelledby]="idTitulo">
      <header class="encabezado">
        <h2 [id]="idTitulo">{{ titulo() }}</h2>
        <ng-content select="[encabezado]" />
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" [titulo]="tituloSinPermiso()">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <ng-content select="[filtros]" />
        @if (!habilitada()) {
          <ui-aviso tono="informacion" data-falta-filtro>{{ mensajeSinFiltro() }}</ui-aviso>
        } @else if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="recargar()">Reintentar</button>
          </ui-aviso>
        } @else {
          <div class="contenedor-tabla">
            <ui-tabla
              [etiqueta]="etiquetaTabla()"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila()"
              [cargando]="cargando()"
              [tituloVacio]="tituloVacio()"
              [descripcionVacio]="descripcionVacio()"
              [varianteVacio]="varianteVacio()"
              accionVacio="Actualizar"
              (accionVacioElegida)="recargar()"
              (activar)="activar.emit($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="tamano"
            [cargando]="cargando()"
            [elementos]="elementos()"
            (ir)="irA($event)"
          />
        }
        <ng-content />
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ListaInv<T> {
  private readonly router = inject(Router);

  readonly titulo = input.required<string>();
  readonly etiquetaTabla = input.required<string>();
  readonly columnas = input.required<readonly ColumnaTabla<T>[]>();
  readonly claveFila = input.required<(fila: T) => string | number>();
  readonly consulta =
    input.required<
      (p: {
        pagina: number;
        tamano: number;
      }) => Promise<ResultadoApi<{ datos: readonly T[]; total: number }>>
    >();
  readonly puedeVer = input(true);
  readonly sinPermiso = input(false);
  readonly tituloSinPermiso = input('No tienes permiso para consultar esta información');
  /** Cambia cuando cambian los filtros: vuelve a la página 1. */
  readonly revision = input<unknown>(0);
  readonly habilitada = input(true);
  readonly mensajeSinFiltro = input('Completa los filtros para consultar.');
  readonly tituloVacio = input('No hay nada que mostrar');
  readonly descripcionVacio = input<string | null>(null);
  readonly varianteVacio = input<'sin-datos' | 'sin-resultados'>('sin-datos');
  readonly elementos = input('elementos');
  readonly activar = output<T>();

  protected readonly idTitulo = `titulo-inv-${siguiente++}`;
  protected readonly tamano = TAMANO_DE_PAGINA;
  protected readonly datos = signal<readonly T[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  private consultaNumero = 0;

  /** ¿Hay una página pedida o por pedir? Para pruebas y pantallas que dependen del resultado. */
  readonly listo = computed(() => !this.cargando() && this.error() === null);

  constructor() {
    effect(() => {
      this.revision();
      if (this.puedeVer() && this.habilitada()) {
        untracked(() => {
          this.pagina.set(1);
          void this.cargar();
        });
      }
    });
  }

  /** Vuelve a pedir la página actual (después de una acción o de un error). */
  recargar(): void {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consultaNumero;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.consulta()({ pagina: this.pagina(), tamano: TAMANO_DE_PAGINA });
    if (mia !== this.consultaNumero) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.datos.set([]);
      this.total.set(0);
      this.error.set(r.error);
    }
  }

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
