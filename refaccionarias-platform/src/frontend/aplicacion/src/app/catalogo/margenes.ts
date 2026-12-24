import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import type { Clasificacion, ErrorDeApi, MargenMinimo } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { Aviso, Boton, EstadoVacio, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { PERMISOS_CAT } from '../ter-cat/permisos';
import { DatosDeFormularioDeMargen, MargenFormulario } from './margen-formulario';

/**
 * Margen mínimo por producto o por categoría (IT-029, C6; SPEC-CAT-001 §5 y §9, FR-CAT-011). Revela el costo: leerlo
 * exige `cat.costo.consultar`. Sin ese permiso la pantalla no se ofrece, no pide nada al servidor y no muestra nada.
 * Vale para toda la empresa: cambiarlo exige además `cat.precio.administrar` (DEC-209), y a quien no lo tiene no se le
 * ofrece. Un precio bajo el margen solo genera una advertencia (DEC-116, punto 3); el margen se mide sobre el precio.
 * Un margen no se borra: se cambia.
 */
@Component({
  selector: 'app-margenes',
  imports: [AjusteFilas, InterruptorFilas, Aviso, Boton, EstadoVacio, PiePaginacion, Tabla],
  template: `
    <section class="pagina" aria-labelledby="titulo-margenes">
      <header class="encabezado">
        <h2 id="titulo-margenes">Margen mínimo</h2>
        @if (puedeCambiar()) {
          <button uiBoton type="button" variante="primario" data-nuevo (click)="abrir(null)">
            Fijar un margen
          </button>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver los márgenes">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else if (puedeVer()) {
        <p class="texto" data-ayuda>
          El margen se mide sobre el precio: (precio − costo) ÷ precio. Un precio por debajo solo
          genera una advertencia; no impide guardarlo. El de un producto manda sobre el de su
          categoría.
        </p>
        @if (!puedeCambiar()) {
          <p class="texto" data-solo-consulta>
            Solo consulta: cambiar un margen requiere además el permiso para administrar precios de
            toda la empresa.
          </p>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else {
          <div class="fila-controles"><ui-interruptor-filas /></div>
          <!-- Diseño 2026-12: la tabla llena el alto libre, se desplaza sola y su encabezado queda fijo. -->
          <div class="contenedor-tabla ajustada" uiAjusteFilas>
            <ui-tabla
              [ajustar]="filas.ajustar()"
              [desplazar]="!filas.ajustar()"
              etiqueta="Márgenes mínimos"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              tituloVacio="Todavía no hay márgenes mínimos"
              [descripcionVacio]="
                puedeCambiar()
                  ? 'Los márgenes reales son del negocio: fija el primero cuando lo tengas.'
                  : 'Los márgenes reales son del negocio: los fija quien administra precios.'
              "
              varianteVacio="sin-datos"
              [accionVacio]="puedeCambiar() ? 'Fijar un margen' : 'Volver a cargar'"
              (accionVacioElegida)="puedeCambiar() ? abrir(null) : cargar()"
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="márgenes"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEditar let-m>
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          [attr.aria-label]="'Cambiar el margen de ' + nombreDe(m)"
          (click)="abrir(m)"
        >
          Cambiar
        </button>
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Margenes {
  private readonly api = inject(CatalogoServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.consultarCosto),
  );
  /** El servidor solo concede `cat.precio.administrar` con alcance de empresa. */
  protected readonly puedeCambiar = computed(
    () => this.puedeVer() && tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarPrecios),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly datos = signal<readonly MargenMinimo[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  private readonly categorias = signal<readonly Clasificacion[]>([]);
  /** Código y nombre de los productos con margen: el margen solo trae su identificador. */
  private readonly productos = signal<ReadonlyMap<string, string>>(new Map());

  private readonly celdaEditar = viewChild<TemplateRef<{ $implicit: MargenMinimo }>>('celdaEditar');
  protected readonly columnas = computed<ColumnaTabla<MargenMinimo>[]>(() => {
    const cats = this.categorias();
    const prods = this.productos();
    return [
      {
        clave: 'alcance',
        encabezado: 'De',
        valor: (m) => (m.conceptoId ? 'Producto' : 'Categoría'),
      },
      {
        clave: 'nombre',
        encabezado: 'Nombre',
        peso: 3,
        valor: (m) =>
          m.conceptoId
            ? (prods.get(m.conceptoId) ?? 'Cargando…')
            : (cats.find((c) => c.id === m.categoriaId)?.nombre ?? 'Cargando…'),
      },
      {
        clave: 'porcentaje',
        encabezado: 'Margen mínimo',
        tipo: 'cifra',
        valor: (m) => `${m.porcentaje} %`,
      },
      ...(this.puedeCambiar()
        ? [{ clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaEditar() }]
        : []),
    ];
  });
  protected readonly claveFila = (m: MargenMinimo) => m.id;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      // Sin `cat.costo.consultar` no se pide nada: el margen revela el costo.
      if (this.puedeVer()) untracked(() => void this.iniciar());
    });
  }

  private async iniciar(): Promise<void> {
    const c = await this.api.listarClasificacion('categorias', { pagina: 1, tamano: 200 });
    if (c.ok) this.categorias.set(c.valor.datos);
    await this.cargar();
  }

  protected nombreDe(m: MargenMinimo): string {
    return m.conceptoId
      ? (this.productos().get(m.conceptoId) ?? 'el producto')
      : (this.categorias().find((c) => c.id === m.categoriaId)?.nombre ?? 'la categoría');
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarMargenes({ pagina: this.pagina(), tamano: this.filas.tamano() });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.datos.set([]);
      this.total.set(0);
      this.error.set(r.error);
      return;
    }
    this.datos.set(r.valor.datos);
    this.total.set(r.valor.total);
    void this.resolverProductos(r.valor.datos, mia);
  }

  private async resolverProductos(margenes: readonly MargenMinimo[], consulta: number) {
    const faltan = margenes
      .map((m) => m.conceptoId)
      .filter((id): id is string => !!id && !this.productos().has(id));
    for (let i = 0; i < faltan.length; i += 6) {
      const lote = await Promise.all(
        faltan.slice(i, i + 6).map((id) => this.api.obtenerConcepto(id)),
      );
      if (consulta !== this.consulta) return;
      this.productos.update((m) => {
        const nuevo = new Map(m);
        lote.forEach((r, j) =>
          nuevo.set(
            faltan[i + j],
            r.ok ? `${r.valor.codigo} · ${r.valor.nombre}` : 'No se pudo leer el producto',
          ),
        );
        return nuevo;
      });
    }
  }

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }

  protected async abrir(margen: MargenMinimo | null): Promise<void> {
    if (!this.puedeCambiar()) return;
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeMargen>(
      MargenFormulario,
      {
        titulo: margen ? `Margen de ${this.nombreDe(margen)}` : 'Fijar un margen mínimo',
        datos: {
          margen,
          nombre: margen ? this.nombreDe(margen) : '',
          categorias: this.categorias(),
        },
      },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
