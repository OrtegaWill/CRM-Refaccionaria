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
import type { ErrorDeApi } from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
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
import { PERMISOS_TER } from '../ter-cat/permisos';
import {
  DatosDeFormularioDeClasificacionTer,
  ElementoTer,
  FormularioDeClasificacionTer,
  VistaTer,
} from './clasificacion-ter-formulario';

const SINGULAR: Readonly<Record<VistaTer, string>> = {
  clasificaciones: 'clasificación',
  tipos: 'tipo de unidad',
};
const PLURAL: Readonly<Record<VistaTer, string>> = {
  clasificaciones: 'clasificaciones de clientes',
  tipos: 'tipos de unidad',
};

/**
 * Clasificaciones de clientes y tipos de unidad (IT-029, C1; SPEC-TER-001 §5.1). Sin semilla: los valores reales son
 * del negocio, y sin tipos no se puede registrar ninguna unidad, así que con la lista vacía la pantalla invita a crear
 * el primero. Escribir una clasificación pide `ter.tercero.editar`; un tipo de unidad, `ter.unidad.administrar`. Nunca
 * se borran: se desactivan. La vista inicial sale de `?vista=tipos` (el formulario de unidad sin tipos llega aquí).
 */
@Component({
  selector: 'app-clasificaciones-ter',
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
    <section class="pagina" aria-labelledby="titulo-clasificaciones-ter">
      <header class="encabezado">
        <h2 id="titulo-clasificaciones-ter">Clasificaciones y tipos de unidad</h2>
        @if (puedeEscribir()) {
          <button uiBoton type="button" variante="primario" data-nueva (click)="abrir(null)">
            {{ nueva() }}
          </button>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar clientes">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-segmentado
            etiqueta="Qué administrar"
            [opciones]="opciones"
            [valor]="vista()"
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
              [etiqueta]="'Lista de ' + plural()"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [tituloVacio]="'Todavía no hay ' + plural()"
              [descripcionVacio]="descripcionVacia()"
              varianteVacio="sin-datos"
              [accionVacio]="nueva()"
              (accionVacioElegida)="abrir(null)"
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            [elementos]="plural()"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEstado let-e>
        <ui-insignia
          [tono]="e.activo ? 'correcto' : 'neutra'"
          [texto]="e.activo ? 'Activo' : 'Inactivo'"
        />
      </ng-template>
      <ng-template #celdaEditar let-e>
        @if (puedeEscribir()) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            [attr.aria-label]="'Editar ' + e.nombre"
            (click)="abrir(e)"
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
export class ClasificacionesTer {
  private readonly api = inject(TercerosServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly opciones = [
    { valor: 'clasificaciones' as VistaTer, etiqueta: 'Clasificaciones de clientes' },
    { valor: 'tipos' as VistaTer, etiqueta: 'Tipos de unidad' },
  ];
  protected readonly vista = signal<VistaTer>(
    inject(ActivatedRoute).snapshot.queryParamMap.get('vista') === 'tipos'
      ? 'tipos'
      : 'clasificaciones',
  );
  protected readonly singular = computed(() => SINGULAR[this.vista()]);
  protected readonly nueva = computed(() =>
    this.vista() === 'tipos' ? 'Nuevo tipo de unidad' : 'Nueva clasificación',
  );
  protected readonly plural = computed(() => PLURAL[this.vista()]);
  protected readonly descripcionVacia = computed(() =>
    this.vista() === 'tipos'
      ? 'Sin un tipo de unidad no se puede registrar ninguna unidad. Crea el primero.'
      : 'Los valores reales son del negocio: crea la primera cuando la tengas.',
  );
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeEscribir = computed(() =>
    tienePermiso(
      this.sesion.permisos(),
      this.vista() === 'tipos' ? PERMISOS_TER.unidades : PERMISOS_TER.editar,
    ),
  );

  protected readonly datos = signal<readonly ElementoTer[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);

  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: ElementoTer }>>('celdaEstado');
  private readonly celdaEditar = viewChild<TemplateRef<{ $implicit: ElementoTer }>>('celdaEditar');
  protected readonly columnas = computed<ColumnaTabla<ElementoTer>[]>(() => [
    { clave: 'clave', encabezado: 'Clave', tipo: 'codigo' },
    { clave: 'nombre', encabezado: 'Nombre', peso: 3 },
    ...(this.vista() === 'tipos'
      ? [
          {
            clave: 'medidaUso',
            encabezado: 'Se mide en',
            valor: (e: ElementoTer) =>
              e.medidaUso === 'horas' ? 'Horas' : e.medidaUso === 'kilometros' ? 'Kilómetros' : '',
          },
        ]
      : []),
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaEditar() },
  ]);
  protected readonly claveFila = (e: ElementoTer) => e.id;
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

  protected cambiar(v: VistaTer | null): void {
    if (!v || v === this.vista()) return;
    this.vista.set(v);
    this.pagina.set(1);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const p = { pagina: this.pagina(), tamano: this.filas.tamano() };
    const r =
      this.vista() === 'tipos'
        ? await this.api.listarTiposDeUnidad(p)
        : await this.api.listarClasificaciones(p);
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(
        r.valor.datos.map((d) => {
          const x = d as { activo?: boolean; activa?: boolean };
          return { ...d, activo: x.activo ?? x.activa ?? true } as ElementoTer;
        }),
      );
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

  protected async abrir(elemento: ElementoTer | null): Promise<void> {
    if (!this.puedeEscribir()) return;
    const vista = this.vista();
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeClasificacionTer>(
      FormularioDeClasificacionTer,
      {
        titulo: elemento ? `Editar ${SINGULAR[vista]}` : this.nueva(),
        datos: { vista, singular: SINGULAR[vista], elemento },
      },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
