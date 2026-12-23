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
import { ActivatedRoute, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import type { Clasificacion, ErrorDeApi, NombreDeClasificacion } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Segmentado,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { PERMISOS_CAT } from '../ter-cat/permisos';
import {
  ClasificacionFormulario,
  DatosDeFormularioDeClasificacion,
} from './clasificacion-formulario';

const SINGULAR: Readonly<Record<NombreDeClasificacion, string>> = {
  categorias: 'categoría',
  marcas: 'marca',
  unidades: 'unidad de medida',
};

/**
 * Clasificaciones del catálogo (IT-024; SPEC-CAT-001 §5.1): categorías (con su jerarquía), marcas y unidades de
 * medida (con sus conversiones). Las categorías, marcas y unidades reales son del negocio y no se siembran: con la
 * lista vacía la pantalla invita a crear la primera. Escribir pide `cat.producto.administrar`.
 */
@Component({
  selector: 'app-clasificaciones',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    EstadoVacio,
    Insignia,
    PiePaginacion,
    Segmentado,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-clasificaciones">
      <header class="encabezado">
        <h2 id="titulo-clasificaciones">Clasificaciones</h2>
        @if (puedeAdministrar()) {
          <button uiBoton type="button" variante="primario" data-nueva (click)="abrir(null)">
            Nueva {{ singular() }}
          </button>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar el catálogo">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-segmentado
            etiqueta="Clasificación"
            [opciones]="opciones"
            [valor]="nombre()"
            (valorChange)="cambiar($event)"
          />
          <ui-interruptor-filas />
        </div>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else {
          <!-- Diseño 2026-12: la tabla llena el alto libre, se desplaza sola y su encabezado queda fijo. -->
          <div class="contenedor-tabla ajustada" uiAjusteFilas>
            <ui-tabla
              [ajustar]="filas.ajustar()"
              [desplazar]="!filas.ajustar()"
              [etiqueta]="'Lista de ' + etiquetaPlural()"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [tituloVacio]="'Todavía no hay ' + etiquetaPlural()"
              descripcionVacio="Los valores reales son del negocio: crea la primera cuando los tengas."
              varianteVacio="sin-datos"
              [accionVacio]="'Nueva ' + singular()"
              (accionVacioElegida)="abrir(null)"
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            [elementos]="etiquetaPlural()"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEstado let-c>
        <ui-insignia
          [tono]="c.activo ? 'correcto' : 'neutra'"
          [texto]="c.activo ? 'Activa' : 'Inactiva'"
        />
      </ng-template>
      <ng-template #celdaEditar let-c>
        @if (puedeAdministrar()) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            [attr.aria-label]="'Editar ' + c.nombre"
            (click)="abrir(c)"
          >
            Editar
          </button>
        }
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Clasificaciones {
  private readonly api = inject(CatalogoServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly opciones = [
    { valor: 'categorias' as NombreDeClasificacion, etiqueta: 'Categorías' },
    { valor: 'marcas' as NombreDeClasificacion, etiqueta: 'Marcas' },
    { valor: 'unidades' as NombreDeClasificacion, etiqueta: 'Unidades de medida' },
  ];
  /** `?clasificacion=unidades` abre directo esa pestaña: es el enlace del formulario del producto (IT-035, H7). */
  protected readonly nombre = signal<NombreDeClasificacion>(
    ((valor) => this.opciones.find((o) => o.valor === valor)?.valor ?? 'categorias')(
      inject(ActivatedRoute).snapshot.queryParamMap.get('clasificacion'),
    ),
  );
  protected readonly singular = computed(() => SINGULAR[this.nombre()]);
  protected readonly etiquetaPlural = computed(
    () => this.opciones.find((o) => o.valor === this.nombre())?.etiqueta.toLowerCase() ?? '',
  );
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.consultarConceptos),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarConceptos),
  );

  protected readonly datos = signal<readonly Clasificacion[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  private todas: readonly Clasificacion[] = [];

  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: Clasificacion }>>('celdaEstado');
  private readonly celdaEditar =
    viewChild<TemplateRef<{ $implicit: Clasificacion }>>('celdaEditar');
  protected readonly columnas = computed<ColumnaTabla<Clasificacion>[]>(() => [
    { clave: 'clave', encabezado: 'Clave', tipo: 'codigo' },
    { clave: 'nombre', encabezado: 'Nombre', peso: 3 },
    ...(this.nombre() === 'categorias'
      ? [
          {
            clave: 'padre',
            encabezado: 'Padre',
            peso: 2,
            valor: (c: Clasificacion) => this.todas.find((x) => x.id === c.padreId)?.nombre ?? '',
          },
        ]
      : []),
    ...(this.nombre() === 'unidades'
      ? [
          {
            clave: 'conversiones',
            encabezado: 'Conversiones',
            tipo: 'cifra' as const,
            valor: (c: Clasificacion) => c.conversiones?.length ?? 0,
          },
        ]
      : []),
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaEditar() },
  ]);
  protected readonly claveFila = (c: Clasificacion) => c.id;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected cambiar(n: NombreDeClasificacion | null): void {
    if (!n || n === this.nombre()) return;
    this.nombre.set(n);
    this.pagina.set(1);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const n = this.nombre();
    const r = await this.api.listarClasificacion(n, {
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
      this.todas = r.valor.datos;
    } else {
      this.datos.set([]);
      this.error.set(r.error);
    }
  }

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }

  protected async abrir(elemento: Clasificacion | null): Promise<void> {
    if (!this.puedeAdministrar()) return;
    const n = this.nombre();
    // Para elegir padre o unidad de conversión se leen todas, no solo la página que se ve.
    const t = await this.api.listarClasificacion(n, { pagina: 1, tamano: 200 });
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeClasificacion>(
      ClasificacionFormulario,
      {
        titulo: elemento ? `Editar ${SINGULAR[n]}` : `Nueva ${SINGULAR[n]}`,
        datos: {
          nombre: n,
          singular: SINGULAR[n],
          elemento,
          todas: t.ok ? t.valor.datos : this.todas,
        },
        ancho: 'amplio',
      },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
