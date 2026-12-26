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
import type { ErrorUi } from '@nucleo/administracion';
import { ControlServicio, ElementoDeCatalogo, NombreDeCatalogo } from '@nucleo/control';
import { Aviso, Boton, EstadoVacio, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Segmentado,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PERMISO_CATALOGOS } from '../compartido/permisos';
import { ReferenciasServicio } from '../compartido/referencias.servicio';
import { PiePaginacion } from '../compartido/pie-paginacion';
import {
  CatalogoElemento,
  DatosDeElemento,
  ETIQUETA_CATALOGO,
  TIPOS_DE_FORMA_DE_PAGO,
} from './catalogo-elemento';

type FiltroActivo = 'todos' | 'activos' | 'inactivos';

/**
 * Catálogos generales (IT-020, alcance 6; SPEC-CORE-002 §5.1): monedas, formas de pago, motivos y
 * divisiones territoriales, con alta, edición y desactivación (con `version`; nunca se borra). El
 * permiso es el de parámetros (`core.parametro.editar`).
 */
@Component({
  selector: 'app-catalogos',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    EstadoVacio,
    PiePaginacion,
    Segmentado,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-catalogos">
      <header class="encabezado">
        <h2 id="titulo-catalogos">Catálogos generales</h2>
        <button
          uiBoton
          type="button"
          variante="primario"
          data-nuevo
          [disabled]="sinPermiso()"
          (click)="nuevo()"
        >
          Nuevo elemento
        </button>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para editar los catálogos">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-segmentado
            etiqueta="Catálogo"
            [opciones]="opcionesCatalogo"
            [valor]="nombre()"
            (valorChange)="cambiarCatalogo($event)"
          />
          <ui-segmentado
            etiqueta="Mostrar"
            [opciones]="opcionesActivo"
            [valor]="filtro()"
            (valorChange)="cambiarFiltro($event)"
          />
          <ui-interruptor-filas />
        </div>

        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        }

        <div class="contenedor-tabla ajustada" uiAjusteFilas>
          <ui-tabla
            [ajustar]="filas.ajustar()"
            [desplazar]="!filas.ajustar()"
            [etiqueta]="'Catálogo de ' + etiqueta()"
            [columnas]="columnas()"
            [filas]="datos()"
            [claveFila]="claveFila"
            [cargando]="cargando()"
            tituloVacio="Este catálogo no tiene elementos"
            descripcionVacio="Crea el primero para empezar."
            varianteVacio="sin-datos"
            accionVacio="Nuevo elemento"
            (accionVacioElegida)="nuevo()"
            (activar)="abrir($event)"
          />
        </div>
        <app-pie-paginacion
          [pagina]="pagina()"
          [total]="total()"
          [tamano]="filas.tamano()"
          [cargando]="cargando()"
          elementos="elementos"
          (ir)="irA($event)"
        />
      }
      <ng-template #celdaEditar let-e>
        <button
          uiBoton
          tamano="compacto"
          type="button"
          variante="fantasma"
          [attr.aria-label]="'Editar ' + e.clave"
          (click)="abrir(e)"
        >
          Editar
        </button>
      </ng-template>
    </section>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Catalogos {
  private readonly api = inject(ControlServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly referencias = inject(ReferenciasServicio);
  /** Nombre de cada tipo de motivo que declaran los módulos: la tabla no muestra la clave interna. */
  private readonly nombresDeTipo = signal<ReadonlyMap<string, string>>(new Map());

  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_CATALOGOS),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly nombre = signal<NombreDeCatalogo>('monedas');
  protected readonly filtro = signal<FiltroActivo>('todos');
  protected readonly datos = signal<readonly ElementoDeCatalogo[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);

  protected readonly etiqueta = computed(() => ETIQUETA_CATALOGO[this.nombre()].toLowerCase());
  protected readonly opcionesCatalogo = (Object.keys(ETIQUETA_CATALOGO) as NombreDeCatalogo[]).map(
    (valor) => ({ valor, etiqueta: ETIQUETA_CATALOGO[valor] }),
  );
  protected readonly opcionesActivo = [
    { valor: 'todos' as FiltroActivo, etiqueta: 'Todos' },
    { valor: 'activos' as FiltroActivo, etiqueta: 'Activos' },
    { valor: 'inactivos' as FiltroActivo, etiqueta: 'Inactivos' },
  ];

  private readonly celdaEditar =
    viewChild<TemplateRef<{ $implicit: ElementoDeCatalogo }>>('celdaEditar');
  protected readonly columnas = computed<ColumnaTabla<ElementoDeCatalogo>[]>(() => {
    const propias: ColumnaTabla<ElementoDeCatalogo>[] =
      this.nombre() === 'motivos'
        ? [
            {
              clave: 'tipo',
              encabezado: 'Tipo',
              valor: (e) => (e.tipo ? (this.nombresDeTipo().get(e.tipo) ?? e.tipo) : '—'),
            },
          ]
        : this.nombre() === 'formas-pago'
          ? [
              {
                clave: 'tipo',
                encabezado: 'Tipo',
                valor: (e) =>
                  TIPOS_DE_FORMA_DE_PAGO.find((t) => t.clave === e.tipo)?.nombre ?? e.tipo ?? '—',
              },
              {
                clave: 'requiereReferencia',
                encabezado: 'Pide folio',
                valor: (e) => (e.requiereReferencia === true ? 'Sí' : 'No'),
              },
            ]
          : this.nombre() === 'divisiones-territoriales'
            ? [{ clave: 'nivel', encabezado: 'Nivel', valor: (e) => e.nivel ?? '—' }]
            : [];
    return [
      { clave: 'clave', encabezado: 'Clave', tipo: 'codigo', peso: 2 },
      { clave: 'descripcion', encabezado: 'Descripción', peso: 4 },
      ...propias,
      { clave: 'activo', encabezado: 'Estado', valor: (e) => (e.activo ? 'Activo' : 'Inactivo') },
      { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaEditar() },
    ];
  });
  protected readonly claveFila = (e: ElementoDeCatalogo) => e.id;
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

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const f = this.filtro();
    const r = await this.api.listarCatalogo(this.nombre(), {
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      activo: f === 'todos' ? null : f === 'activos',
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
      if (this.nombre() === 'motivos' && this.nombresDeTipo().size === 0) {
        const tipos = await this.referencias.tiposDeMotivo();
        if (tipos.ok)
          this.nombresDeTipo.set(new Map(tipos.valor.datos.map((t) => [t.clave, t.nombre])));
      }
    } else {
      this.datos.set([]);
      this.error.set(r.error);
    }
  }

  protected cambiarCatalogo(valor: NombreDeCatalogo | null): void {
    if (!valor || valor === this.nombre()) return;
    this.nombre.set(valor);
    this.pagina.set(1);
    void this.cargar();
  }

  protected cambiarFiltro(valor: FiltroActivo | null): void {
    if (!valor || valor === this.filtro()) return;
    this.filtro.set(valor);
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected nuevo(): Promise<void> {
    return this.abrirFormulario(null);
  }

  protected abrir(elemento: ElementoDeCatalogo): Promise<void> {
    return this.abrirFormulario(elemento);
  }

  private async abrirFormulario(elemento: ElementoDeCatalogo | null): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, DatosDeElemento>(CatalogoElemento, {
      titulo: elemento ? `Editar ${elemento.clave}` : `Nuevo elemento de ${this.etiqueta()}`,
      datos: { catalogo: this.nombre(), elemento },
    });
    await firstValueFrom(ref.cerrado);
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
