import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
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
import { AtajosServicio, IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import type {
  ErrorDeApi,
  EstadoDeUnidad,
  PropietarioDeUnidad,
  TipoDeUnidad,
  Unidad,
} from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import {
  Aviso,
  Boton,
  ContextoSuperposicion,
  EstadoVacio,
  NotificacionServicio,
  SuperposicionServicio,
  Tecla,
} from '@ui';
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
import { confirmar } from '../administracion/compartido/confirmacion';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { CambioPropietario, DatosDeCambioPropietario } from './cambio-propietario';
import { mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_TER } from '../ter-cat/permisos';
import { DatosDeFormularioDeUnidad, UnidadFormulario } from './unidad-formulario';
import { PropietariosDeUnidad } from './propietarios';
import { SECCIONES_DE_UNIDAD } from './secciones-de-unidad';
import type { SeccionDeUnidad } from './secciones-de-unidad';

type Filtro = 'activa' | 'baja' | 'todos';

/**
 * Unidades de los clientes (IT-024; SPEC-TER-001 §5.1): lista con búsqueda y filtro por estado, alta, edición,
 * baja y reactivación (DEC-116, decisión 13), el historial de propietarios y su cambio en unidades activas (IT-633).
 * Todo con `ter.unidad.administrar`. TER no sabe qué es la unidad: lo que agrega AUT va aparte.
 */
@Component({
  selector: 'app-unidades',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    Busqueda,
    EstadoVacio,
    PiePaginacion,
    Segmentado,
    Tabla,
    Tecla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-unidades">
      <header class="encabezado">
        <h2 id="titulo-unidades">Unidades</h2>
        <button
          uiBoton
          type="button"
          variante="primario"
          data-nueva
          [disabled]="sinPermiso()"
          (click)="abrir(null)"
        >
          Nueva unidad <kbd uiTecla>Alt N</kbd>
        </button>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para administrar unidades">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-busqueda
            etiqueta="Buscar unidad"
            marcador="Identificador o descripción"
            atajo="Alt B"
            [(valor)]="texto"
            (buscar)="buscar()"
            (accion)="buscar()"
          />
          <ui-segmentado
            etiqueta="Estado de la unidad"
            [opciones]="opcionesEstado"
            [valor]="estado()"
            (valorChange)="cambiarEstado($event)"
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
              etiqueta="Unidades"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [conservarFilas]="conservarFilas()"
              tituloVacio="No hay unidades"
              descripcionVacio="Registra la primera o cambia el filtro."
              varianteVacio="sin-datos"
              accionVacio="Nueva unidad"
              (accionVacioElegida)="abrir(null)"
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="unidades"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaAcciones let-u>
        <span class="acciones-fila acciones-unidad">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            [attr.aria-label]="'Editar la unidad ' + u.identificador"
            (click)="abrir(u)"
          >
            Editar
          </button>
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            [attr.aria-label]="'Propietarios de la unidad ' + u.identificador"
            (click)="propietarios(u)"
          >
            Propietarios
          </button>
          <!-- Diseño 2026-12: las demás acciones van en «Más acciones» para que la fila no se corte. -->
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            data-mas-acciones
            [attr.aria-label]="'Más acciones de la unidad ' + u.identificador"
            (click)="masAcciones(u)"
          >
            Más acciones
          </button>
        </span>
      </ng-template>
      <ng-template #menuAcciones let-u let-ref="ref">
        <div class="menu-acciones-unidad">
          @for (s of visibles(); track s.id) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              tamano="compacto"
              [attr.data-seccion]="s.id"
              [attr.aria-label]="s.etiqueta + ' de la unidad ' + u.identificador"
              (click)="ref.cerrar('seccion:' + s.id)"
            >
              {{ s.etiqueta }}
            </button>
          }
          @if (u.estado === 'activa' && puedeVer()) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              tamano="compacto"
              data-cambiar-propietario
              [attr.aria-label]="'Cambiar propietario de la unidad ' + u.identificador"
              (click)="ref.cerrar('cambiar')"
            >
              Cambiar propietario
            </button>
          }
          @if (u.estado === 'activa') {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              tamano="compacto"
              data-baja
              [attr.aria-label]="'Dar de baja la unidad ' + u.identificador"
              (click)="ref.cerrar('baja')"
            >
              Dar de baja
            </button>
          } @else {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              tamano="compacto"
              data-reactivar
              [attr.aria-label]="'Reactivar la unidad ' + u.identificador"
              (click)="ref.cerrar('activa')"
            >
              Reactivar
            </button>
          }
        </div>
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  styles: `
    .acciones-unidad {
      min-width: 0;
    }
    .menu-acciones-unidad {
      display: flex;
      flex-direction: column;
      align-items: stretch;
      gap: var(--space-2);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Unidades {
  private readonly api = inject(TercerosServicio);
  private readonly router = inject(Router);
  protected readonly superposicion = inject(SuperposicionServicio);
  /** Secciones que otros módulos agregan a la unidad; TER no sabe cuáles hay (IT-032). */
  private readonly secciones: readonly SeccionDeUnidad[] =
    inject(SECCIONES_DE_UNIDAD, { optional: true }) ?? [];
  protected readonly visibles = computed(() =>
    this.secciones.filter((s) => s.visible(this.sesion.permisos())),
  );
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly busqueda = viewChild(Busqueda);

  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.unidades),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly datos = signal<readonly Unidad[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly texto = signal('');
  protected readonly estado = signal<Filtro>('activa');
  /** Consulta (página, tamaño, texto y estado) de las filas que hay en `datos`; `null` si no hay filas de una consulta válida. */
  private readonly consultaMostrada = signal<string | null>(null);
  /** Releer la misma consulta conserva las filas y el foco (IT-809); cambiar filtro, página o tamaño las quita. */
  protected readonly conservarFilas = computed(
    () => this.consultaMostrada() !== null && this.consultaMostrada() === this.claveDeConsulta(),
  );
  private tipos: readonly TipoDeUnidad[] = [];

  protected readonly opcionesEstado = [
    { valor: 'activa' as Filtro, etiqueta: 'Activas' },
    { valor: 'baja' as Filtro, etiqueta: 'De baja' },
    { valor: 'todos' as Filtro, etiqueta: 'Todas' },
  ];
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Unidad }>>('celdaAcciones');
  private readonly menuAcciones =
    viewChild.required<TemplateRef<ContextoSuperposicion<Unidad, string>>>('menuAcciones');
  protected readonly columnas = computed<ColumnaTabla<Unidad>[]>(() => [
    { clave: 'identificador', encabezado: 'Identificador', tipo: 'codigo', peso: 2 },
    { clave: 'tipo', encabezado: 'Tipo', valor: (u) => u.tipoUnidad.nombre },
    { clave: 'descripcion', encabezado: 'Descripción', peso: 2, valor: (u) => u.descripcion ?? '' },
    {
      clave: 'propietario',
      encabezado: 'Propietario',
      peso: 2,
      valor: (u) => u.propietarioActual.nombre,
    },
    {
      clave: 'uso',
      encabezado: 'Uso',
      tipo: 'cifra',
      valor: (u) =>
        u.lecturaUso === null ? '' : `${u.lecturaUso} ${u.medidaUso === 'horas' ? 'h' : 'km'}`,
    },
    {
      clave: 'acciones',
      encabezado: 'Acciones',
      peso: 5,
      minimo: 7,
      plantilla: this.celdaAcciones(),
    },
  ]);
  protected readonly claveFila = (u: Unidad) => u.id;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    const atajos = inject(AtajosServicio);
    const destino = inject(DestroyRef);
    destino.onDestroy(
      atajos.registrar({
        tecla: 'Alt+N',
        alcance: 'pantalla',
        descripcion: 'Nueva unidad',
        accion: () => void this.abrir(null),
      }),
    );
    destino.onDestroy(
      atajos.registrar({
        tecla: 'Alt+B',
        alcance: 'pantalla',
        descripcion: 'Buscar unidad',
        accion: () => this.busqueda()?.enfocar(),
      }),
    );
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  private claveDeConsulta(): string {
    return `${this.pagina()}|${this.filas.tamano()}|${this.texto().trim()}|${this.estado()}`;
  }

  protected async cargar(): Promise<void> {
    const clave = this.claveDeConsulta();
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarUnidades({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      q: this.texto().trim() || undefined,
      estado: this.estado(),
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
      this.consultaMostrada.set(clave);
    } else {
      this.datos.set([]);
      this.consultaMostrada.set(null);
      this.error.set(r.error);
    }
  }

  protected buscar(): void {
    this.pagina.set(1);
    void this.cargar();
  }

  protected cambiarEstado(v: Filtro | null): void {
    if (!v || v === this.estado()) return;
    this.estado.set(v);
    this.buscar();
  }

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }

  protected async abrir(unidad: Unidad | null): Promise<void> {
    if (this.tipos.length === 0) {
      const t = await this.api.listarTiposDeUnidad();
      if (t.ok) this.tipos = t.valor.datos;
    }
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeUnidad>(
      UnidadFormulario,
      {
        titulo: unidad ? `Unidad ${unidad.identificador}` : 'Nueva unidad',
        datos: { tipos: this.tipos, unidad },
      },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  /** Diseño 2026-12: las acciones que no caben en la fila (secciones, cambio de propietario, baja o reactivar). */
  protected async masAcciones(u: Unidad): Promise<void> {
    const ref = this.superposicion.abrirDialogo<string, Unidad>(this.menuAcciones(), {
      titulo: `Unidad ${u.identificador}`,
      datos: u,
    });
    // La acción corre ya cerrado el menú: así el foco vuelve a «Más acciones» y de ahí al panel que se abra.
    const accion = await firstValueFrom(ref.cerrado);
    if (!accion) return;
    if (accion === 'cambiar') this.cambiarPropietario(u);
    else if (accion === 'baja' || accion === 'activa') await this.cambiarEstadoDe(u, accion);
    else if (accion.startsWith('seccion:'))
      this.visibles()
        .find((x) => 'seccion:' + x.id === accion)
        ?.abrir(u, this.superposicion);
  }

  protected async propietarios(u: Unidad): Promise<void> {
    const r = await this.api.listarPropietarios(u.id);
    const lista: readonly PropietarioDeUnidad[] = r.ok ? r.valor : [];
    this.superposicion.abrirPanel(PropietariosDeUnidad, {
      titulo: `Propietarios de ${u.identificador}`,
      datos: { propietarios: lista, error: r.ok ? null : r.error.mensaje, fecha: mostrarFecha },
    });
  }

  protected cambiarPropietario(u: Unidad): void {
    this.superposicion.abrirPanel<boolean, DatosDeCambioPropietario>(CambioPropietario, {
      titulo: `Cambiar propietario de ${u.identificador}`,
      datos: { unidad: u },
      releer: () => void this.cargar(),
    });
  }

  /** Baja o reactivación: `PUT` con el estado nuevo y `version`. La reactivación queda en bitácora (DEC-116). */
  protected async cambiarEstadoDe(u: Unidad, nuevo: EstadoDeUnidad): Promise<void> {
    const si = await confirmar(this.superposicion, {
      titulo: nuevo === 'baja' ? 'Dar de baja la unidad' : 'Reactivar la unidad',
      mensaje:
        nuevo === 'baja'
          ? `¿Dar de baja la unidad ${u.identificador}? Se conserva su historial y se puede reactivar.`
          : `¿Reactivar la unidad ${u.identificador}? Queda en bitácora.`,
      textoConfirmar: nuevo === 'baja' ? 'Dar de baja' : 'Reactivar',
      destructiva: nuevo === 'baja',
    });
    if (!si) return;
    this.error.set(null);
    const cuerpo = { estado: nuevo, version: u.version };
    const r = await new IntentoLogico().ejecutar(cuerpo, (k) =>
      this.api.editarUnidad(u.id, cuerpo, k),
    );
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(nuevo === 'baja' ? 'Unidad dada de baja' : 'Unidad reactivada');
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
