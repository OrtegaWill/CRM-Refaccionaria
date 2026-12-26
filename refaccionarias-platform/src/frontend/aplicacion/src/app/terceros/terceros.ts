import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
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
import { AtajosServicio, SesionServicio, tienePermiso } from '@nucleo';
import type { ErrorDeApi } from '@nucleo/terceros';
import { ClasificacionDeTercero, RolDeTercero, TercerosServicio, Tercero } from '@nucleo/terceros';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio, Tecla } from '@ui';
import {
  AjusteFilas,
  Busqueda,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Segmentado,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { PERMISOS_TER } from '../ter-cat/permisos';
import { IndicadoresTerceros } from './indicadores-terceros';
import { ResultadoDeTerceroNuevo, TerceroFormulario } from './tercero-formulario';

type FiltroDeRol = 'todos' | RolDeTercero;

/**
 * Terceros (IT-024; SPEC-TER-001 §5.1): lista paginada con búsqueda en el servidor (nombre, nombre comercial,
 * identificador fiscal y teléfono de los contactos), filtro por rol y por incompletos, alta con búsqueda de
 * duplicados, acceso a la ficha y a la importación (IT-203, IT-228; §14.10, con `ter.tercero.importar`). Se lee con `ter.tercero.consultar`; dar de alta pide `ter.tercero.crear`.
 */
@Component({
  selector: 'app-terceros',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    Busqueda,
    EstadoVacio,
    IndicadoresTerceros,
    Insignia,
    PiePaginacion,
    Segmentado,
    Tabla,
    Tecla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-terceros">
      <header class="encabezado">
        <h2 id="titulo-terceros">Terceros</h2>
        @if (puedeImportar()) {
          <button uiBoton type="button" data-importar (click)="importar()">
            Importar clientes y proveedores
          </button>
        }
        @if (puedeCrear()) {
          <button uiBoton type="button" variante="primario" data-nuevo (click)="nuevo()">
            Nuevo tercero <kbd uiTecla>Alt N</kbd>
          </button>
        }
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar terceros">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <app-indicadores-terceros />
        <div class="herramientas">
          <ui-busqueda
            etiqueta="Buscar tercero"
            marcador="Nombre, identificador fiscal o teléfono"
            atajo="Alt B"
            [(valor)]="texto"
            (buscar)="buscar()"
            (accion)="buscar()"
          />
          <ui-segmentado
            etiqueta="Filtrar por rol"
            [opciones]="opcionesRol"
            [valor]="rol()"
            (valorChange)="cambiarRol($event)"
          />
          <label class="casilla-fila">
            <input
              class="casilla"
              type="checkbox"
              data-incompletos
              [checked]="soloIncompletos()"
              (change)="cambiarIncompletos($any($event.target).checked)"
            />
            Solo incompletos
          </label>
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
              etiqueta="Terceros"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [tituloVacio]="hayFiltro() ? 'Ningún tercero coincide' : 'Todavía no hay terceros'"
              [descripcionVacio]="
                hayFiltro() ? 'Cambia la búsqueda o el filtro.' : 'Crea el primero para empezar.'
              "
              [varianteVacio]="hayFiltro() ? 'sin-resultados' : 'sin-datos'"
              [accionVacio]="hayFiltro() ? 'Quitar filtros' : 'Nuevo tercero'"
              (accionVacioElegida)="accionVacia()"
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="terceros"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEstado let-t>
        <span class="insignias">
          @if (t.estado === 'inactivo') {
            <ui-insignia tono="neutra" texto="Inactivo" />
          }
          @if (t.bloqueadoVentas || t.bloqueadoCompras) {
            <ui-insignia tono="peligro" texto="Bloqueado" />
          }
          @if (t.incompleto) {
            <ui-insignia tono="advertencia" texto="Incompleto" />
          }
          @if (
            t.estado === 'activo' && !t.bloqueadoVentas && !t.bloqueadoCompras && !t.incompleto
          ) {
            <ui-insignia tono="correcto" texto="Activo" />
          }
        </span>
      </ng-template>
      <ng-template #celdaAbrir let-t>
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          [attr.aria-label]="'Abrir la ficha de ' + t.nombre"
          (click)="abrir(t)"
        >
          Abrir
        </button>
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Terceros {
  private readonly api = inject(TercerosServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly busqueda = viewChild(Busqueda);

  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeCrear = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.crear),
  );

  protected readonly puedeImportar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.importar),
  );
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly datos = signal<readonly Tercero[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly texto = signal('');
  protected readonly rol = signal<FiltroDeRol>('todos');
  protected readonly soloIncompletos = signal(false);
  private clasificaciones: readonly ClasificacionDeTercero[] = [];

  protected readonly opcionesRol = [
    { valor: 'todos' as FiltroDeRol, etiqueta: 'Todos' },
    { valor: 'cliente' as FiltroDeRol, etiqueta: 'Clientes' },
    { valor: 'proveedor' as FiltroDeRol, etiqueta: 'Proveedores' },
    { valor: 'prospecto' as FiltroDeRol, etiqueta: 'Prospectos' },
  ];
  protected readonly hayFiltro = computed(
    () => this.rol() !== 'todos' || this.texto().trim() !== '' || this.soloIncompletos(),
  );

  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Tercero }>>('celdaEstado');
  private readonly celdaAbrir = viewChild<TemplateRef<{ $implicit: Tercero }>>('celdaAbrir');
  protected readonly columnas = computed<ColumnaTabla<Tercero>[]>(() => [
    { clave: 'nombre', encabezado: 'Nombre', peso: 3 },
    {
      clave: 'identificadorFiscal',
      encabezado: 'Identificador fiscal',
      tipo: 'codigo',
      peso: 2,
      valor: (t) => t.identificadorFiscal ?? '',
    },
    {
      clave: 'roles',
      encabezado: 'Roles',
      peso: 2,
      valor: (t) => t.roles.map((r) => ETIQUETA_ROL[r]).join(', '),
    },
    {
      clave: 'telefono',
      encabezado: 'Teléfono',
      tipo: 'codigo',
      valor: (t) => t.contactoPrincipal?.telefono ?? '',
    },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAbrir() },
  ]);
  protected readonly claveFila = (t: Tercero) => t.id;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    // Al volver de la importación, el foco regresa a su entrada.
    if (this.router.currentNavigation()?.extras.state?.['foco'] === 'importar')
      afterNextRender(() =>
        this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-importar]')?.focus(),
      );
    const atajos = inject(AtajosServicio);
    const destino = inject(DestroyRef);
    destino.onDestroy(
      atajos.registrar({
        tecla: 'Alt+N',
        alcance: 'pantalla',
        descripcion: 'Nuevo tercero',
        accion: () => void this.nuevo(),
      }),
    );
    destino.onDestroy(
      atajos.registrar({
        tecla: 'Alt+B',
        alcance: 'pantalla',
        descripcion: 'Buscar tercero',
        accion: () => this.busqueda()?.enfocar(),
      }),
    );
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarTerceros({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      q: this.texto().trim() || undefined,
      rol: this.rol() === 'todos' ? null : (this.rol() as RolDeTercero),
      incompleto: this.soloIncompletos() ? true : null,
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.datos.set([]);
      this.error.set(r.error);
    }
  }

  protected buscar(): void {
    this.pagina.set(1);
    void this.cargar();
  }

  protected cambiarRol(valor: FiltroDeRol | null): void {
    if (!valor || valor === this.rol()) return;
    this.rol.set(valor);
    this.buscar();
  }

  protected cambiarIncompletos(v: boolean): void {
    this.soloIncompletos.set(v);
    this.buscar();
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected accionVacia(): void {
    if (!this.hayFiltro()) {
      void this.nuevo();
      return;
    }
    this.texto.set('');
    this.rol.set('todos');
    this.soloIncompletos.set(false);
    this.buscar();
  }

  protected importar(): void {
    void this.router.navigate(['/clientes/importacion']);
  }

  protected async nuevo(): Promise<void> {
    if (!this.puedeCrear()) return;
    if (this.clasificaciones.length === 0) {
      const c = await this.api.listarClasificaciones();
      if (c.ok) this.clasificaciones = c.valor.datos;
    }
    const ref = this.superposicion.abrirPanel<ResultadoDeTerceroNuevo, unknown>(TerceroFormulario, {
      titulo: 'Nuevo tercero',
      datos: { clasificaciones: this.clasificaciones },
    });
    const r = await firstValueFrom(ref.cerrado);
    if (r) void this.router.navigate(['/clientes/terceros', r.id]);
  }

  protected abrir(t: Tercero): void {
    void this.router.navigate(['/clientes/terceros', t.id]);
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}

export const ETIQUETA_ROL: Readonly<Record<RolDeTercero, string>> = {
  cliente: 'Cliente',
  proveedor: 'Proveedor',
  prospecto: 'Prospecto',
};
