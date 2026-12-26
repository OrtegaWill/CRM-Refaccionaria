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
import {
  CrmServicio,
  type TipoDeInteraccion,
  type VencimientoDeTarea,
  type ErrorDeApi,
  type FilaDeSeguimiento,
  type FuenteDeSeguimiento,
} from '@nucleo/crm';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { formatearMoneda } from '@nucleo/formato/formato';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Segmentado,
  Selector,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { ETIQUETA_TIPO, SITUACION, fechaCorta } from './etiquetas';
import { mostrarFecha } from '../ter-cat/comun';
import { PanelDeNuevaTarea, type DatosDelPanelDeNuevaTarea } from './panel-nueva-tarea';
import { PanelDeRegistro, type DatosDelPanelDeRegistro } from './panel-registro';
import { PERMISOS_CRM, puedeLeerCrm } from './permisos';
import { SelectorResponsable } from './selector-responsable';

/** Solo las cotizaciones de Ventas tienen pantalla propia a la que enlazar. */
const TIPO_COTIZACION = 'ven.cotizacion';

/**
 * Documentos por seguir (SPEC-CRM-001 §6.1, puntos 5 y 10): abiertos, por vencer y vencidos de la fuente elegida
 * (cotizaciones, presupuestos o recomendaciones; el título lo da el servidor), con su último seguimiento y la tarea
 * abierta de cualquiera. CRM consulta y enlaza; nunca cambia un documento (BR-CRM-004): una cotización se convierte,
 * pierde o rehace en «Abrir cotización»; los demás documentos solo admiten seguimiento y tareas. `porVencer` y
 * `estado` los da el servidor. Sin fuentes (`fuentes: []`) no es un error: la lista queda vacía.
 */
import { IndicadoresSeguimiento } from './indicadores-seguimiento';

/** Filtro «Vista de documentos»: las vistas del servidor más «Todos» (PR 687). */
type FiltroDeVista = 'abiertos' | 'porVencer' | 'vencidos' | 'todos';
/** El valor de «Todos» en el combo «Documento» (DEC-320 a). */
const TODAS_LAS_FUENTES = 'todos';
@Component({
  selector: 'app-crm-cotizaciones',
  imports: [
    AjusteFilas,
    IndicadoresSeguimiento,
    InterruptorFilas,
    Aviso,
    Boton,
    EstadoVacio,
    Insignia,
    PiePaginacion,
    Segmentado,
    Selector,
    SelectorResponsable,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-cotizaciones">
      <header class="encabezado">
        <h2 id="titulo-cotizaciones">{{ titulo() }}</h2>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver el seguimiento">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <app-indicadores-seguimiento />
        <div class="herramientas">
          <ui-segmentado
            etiqueta="Vista de documentos"
            [opciones]="opcionesDeVista"
            [valor]="vista()"
            (valorChange)="cambiarVista($event)"
          />
          @if (fuentes().length > 1) {
            <ui-selector
              etiqueta="Documento"
              [opciones]="opcionesDeFuente()"
              [valor]="tipo()"
              (valorChange)="cambiarTipo($event)"
            />
          }
          @if (veATodos()) {
            <app-selector-responsable
              etiqueta="Responsable"
              combo
              todos="Todos"
              marcador="Todos"
              [valor]="responsableId()"
              (valorChange)="cambiarResponsable($event)"
            />
          }
          <ui-interruptor-filas />
        </div>

        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else {
          <!-- Diseño 2026-12: la tabla llena el alto libre, se desplaza sola y su encabezado queda fijo. -->
          <div class="contenedor-tabla ajustada" uiAjusteFilas>
            <ui-tabla
              [ajustar]="filas.ajustar()"
              [desplazar]="!filas.ajustar()"
              [etiqueta]="titulo()"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [tituloVacio]="tituloVacio()"
              [varianteVacio]="hayFiltro() ? 'sin-resultados' : 'sin-datos'"
              [accionVacio]="hayFiltro() ? 'Quitar filtros' : ''"
              (accionVacioElegida)="quitarFiltros()"
              (activar)="registrar($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            [elementos]="titulo().toLowerCase()"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaFolio let-f>
        {{ f.folio }}
        @if (f.porVencer) {
          <ui-insignia tono="advertencia" texto="Por vencer" />
        } @else if (f.estado === 'vencida') {
          <ui-insignia tono="peligro" texto="Vencida" />
        } @else if (f.estado === 'rechazada') {
          <ui-insignia tono="peligro" texto="Rechazada" />
        }
      </ng-template>
      <ng-template #celdaUltima let-f>
        @if (f.ultimaInteraccion; as u) {
          {{ etiquetaDeTipo(u.tipo) }} · {{ mostrarFecha(u.momento) }} · {{ u.autor.nombre }}
        } @else {
          Sin seguimiento
        }
      </ng-template>
      <ng-template #celdaTarea let-f>
        @if (f.tareaAbierta; as t) {
          {{ t.asunto }} · {{ fechaCorta(t.fechaCompromiso) }}
          @if (t.vencimiento; as v) {
            <ui-insignia [tono]="situacionDe(v).tono" [texto]="situacionDe(v).texto" />
          }
        } @else {
          Ninguna
        }
      </ng-template>
      <ng-template #celdaAcciones let-f>
        @if (puedeEscribir()) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            data-registrar
            [attr.aria-label]="'Registrar seguimiento de ' + f.folio"
            (click)="registrar(f)"
          >
            Registrar seguimiento
          </button>
        }
        @if (puedeEscribir() && !esCotizacion(f)) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            data-tarea
            [attr.aria-label]="'Crear tarea de ' + f.folio"
            (click)="crearTarea(f)"
          >
            Crear tarea
          </button>
        }
        @if (puedeAbrirCotizacion() && esCotizacion(f)) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            data-abrir
            [attr.aria-label]="'Abrir cotización ' + f.folio"
            (click)="abrirCotizacion(f)"
          >
            Abrir cotización
          </button>
        }
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Cotizaciones {
  private readonly api = inject(CrmServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly entorno = inject(ENTORNO);

  protected readonly filas = inject(FilasServicio);
  protected readonly etiquetaDeTipo = (t: TipoDeInteraccion) => ETIQUETA_TIPO[t];
  protected readonly situacionDe = (v: VencimientoDeTarea) => SITUACION[v];
  protected readonly fechaCorta = fechaCorta;
  protected readonly mostrarFecha = mostrarFecha;

  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !puedeLeerCrm(this.sesion.permisos()),
  );
  protected readonly puedeVer = computed(
    () => this.sesion.permisosListos() && puedeLeerCrm(this.sesion.permisos()),
  );
  protected readonly puedeEscribir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CRM.registrar),
  );
  protected readonly veATodos = computed(
    () => tienePermiso(this.sesion.permisos(), PERMISOS_CRM.consultarTodas) && this.puedeEscribir(),
  );
  /** Sin la bandera `cotizaciones` el enlace no aparece (punto 10). */
  protected readonly puedeAbrirCotizacion = computed(
    () => this.entorno.banderas?.cotizaciones === true,
  );

  protected readonly opcionesDeVista = [
    { valor: 'abiertos' as FiltroDeVista, etiqueta: 'Abiertos' },
    { valor: 'porVencer' as FiltroDeVista, etiqueta: 'Por vencer' },
    { valor: 'vencidos' as FiltroDeVista, etiqueta: 'Vencidos' },
    { valor: 'todos' as FiltroDeVista, etiqueta: 'Todos' },
  ];
  protected readonly vista = signal<FiltroDeVista>('abiertos');
  /** `?tipo=` elige la fuente con que se abre; sin él, la primera que dé el servidor. */
  protected readonly tipo = signal<string | null>(
    inject(ActivatedRoute).snapshot.queryParamMap.get('tipo'),
  );
  protected readonly responsableId = signal<string | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly datos = signal<readonly FilaDeSeguimiento[]>([]);
  protected readonly fuentes = signal<readonly FuenteDeSeguimiento[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);

  /** DEC-320 a (Ortega, 2026-12-24): «Todos» junta las fuentes; el servidor intercala por vigencia. */
  protected readonly opcionesDeFuente = computed(() => [
    { valor: TODAS_LAS_FUENTES, etiqueta: 'Todos' },
    ...this.fuentes().map((f) => ({ valor: f.tipo, etiqueta: f.titulo })),
  ]);
  protected readonly todasLasFuentes = computed(() => this.tipo() === TODAS_LAS_FUENTES);
  /** El título de la fuente elegida; sin fuentes, el nombre de la subsección. */
  protected readonly titulo = computed(
    () => this.fuentes().find((f) => f.tipo === this.tipo())?.titulo ?? 'Por seguir',
  );
  protected readonly tituloVacio = computed(() => {
    if (this.hayFiltro()) return 'Nada coincide. Quite filtros.';
    return this.fuentes().length === 0
      ? 'No hay nada por seguir.'
      : `No hay nada por seguir en «${this.titulo()}».`;
  });
  protected readonly hayFiltro = computed(
    () => this.vista() !== 'abiertos' || this.responsableId() !== null,
  );

  private readonly celdaFolio =
    viewChild<TemplateRef<{ $implicit: FilaDeSeguimiento }>>('celdaFolio');
  private readonly celdaUltima =
    viewChild<TemplateRef<{ $implicit: FilaDeSeguimiento }>>('celdaUltima');
  private readonly celdaTarea =
    viewChild<TemplateRef<{ $implicit: FilaDeSeguimiento }>>('celdaTarea');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: FilaDeSeguimiento }>>('celdaAcciones');
  private readonly conVigencia = computed(
    () => this.datos().length === 0 || this.datos().some((f) => f.vigenteHasta !== null),
  );
  protected readonly columnas = computed<ColumnaTabla<FilaDeSeguimiento>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', peso: 3, plantilla: this.celdaFolio() },
    // Con «Todos» cada fila dice de qué documento es.
    ...(this.todasLasFuentes()
      ? [
          {
            clave: 'documento',
            encabezado: 'Documento',
            peso: 2,
            valor: (f: FilaDeSeguimiento) =>
              this.fuentes().find((x) => x.tipo === f.tipo)?.titulo ?? f.tipo,
          },
        ]
      : []),
    { clave: 'cliente', encabezado: 'Cliente', peso: 2, valor: (f) => f.tercero.nombre },
    {
      clave: 'importe',
      encabezado: 'Importe',
      tipo: 'cifra',
      valor: (f) => formatearMoneda(f.importe, f.moneda),
    },
    // Lo que no vence (las recomendaciones) no lleva la columna.
    ...(this.conVigencia()
      ? [
          {
            clave: 'vigencia',
            encabezado: 'Vigencia',
            tipo: 'codigo' as const,
            valor: (f: FilaDeSeguimiento) => fechaCorta(f.vigenteHasta),
          },
        ]
      : []),
    { clave: 'ultima', encabezado: 'Último seguimiento', peso: 2, plantilla: this.celdaUltima() },
    { clave: 'tarea', encabezado: 'Tarea abierta', peso: 2, plantilla: this.celdaTarea() },
    // Las dos acciones caben a 1280×720: una cortada se ve pero no se puede pulsar (IT-078).
    { clave: 'acciones', encabezado: 'Acciones', peso: 5, plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (f: FilaDeSeguimiento) => f.id;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      if (this.puedeVer()) {
        untracked(() => void this.cargar());
      }
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.obtenerSeguimiento({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      vista: this.vista(),
      ...(this.tipo() ? { tipo: this.tipo()! } : {}),
      ...(this.responsableId() ? { responsableId: this.responsableId()! } : {}),
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
      this.fuentes.set(r.valor.fuentes);
      if (this.tipo() === null) this.tipo.set(r.valor.tipo);
    } else {
      this.datos.set([]);
      this.error.set(r.error);
    }
  }

  private recargar(): void {
    this.pagina.set(1);
    void this.cargar();
  }

  protected cambiarVista(v: FiltroDeVista | null): void {
    if (!v || v === this.vista()) return;
    this.vista.set(v);
    this.recargar();
  }

  protected cambiarTipo(v: string | null): void {
    if (!v || v === this.tipo()) return;
    this.tipo.set(v);
    this.recargar();
  }

  protected cambiarResponsable(v: string | null): void {
    if (v === this.responsableId()) return;
    this.responsableId.set(v);
    this.recargar();
  }

  protected quitarFiltros(): void {
    this.vista.set('abiertos');
    this.responsableId.set(null);
    this.recargar();
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected async registrar(f: FilaDeSeguimiento): Promise<void> {
    if (!this.puedeEscribir()) return;
    const ref = this.superposicion.abrirPanel<unknown, DatosDelPanelDeRegistro>(PanelDeRegistro, {
      titulo: 'Registrar seguimiento',
      datos: { tercero: f.tercero, relacionado: { tipo: f.tipo, id: f.id, folio: f.folio } },
    });
    if (await firstValueFrom(ref.cerrado)) void this.cargar();
  }

  protected esCotizacion(f: FilaDeSeguimiento): boolean {
    return f.tipo === TIPO_COTIZACION;
  }

  protected async crearTarea(f: FilaDeSeguimiento): Promise<void> {
    if (!this.puedeEscribir()) return;
    const ref = this.superposicion.abrirPanel<unknown, DatosDelPanelDeNuevaTarea>(
      PanelDeNuevaTarea,
      {
        titulo: 'Nueva tarea',
        datos: { tercero: f.tercero, relacionado: { tipo: f.tipo, id: f.id, folio: f.folio } },
      },
    );
    if (await firstValueFrom(ref.cerrado)) void this.cargar();
  }

  protected abrirCotizacion(f: FilaDeSeguimiento): void {
    void this.router.navigate(['/ventas/cotizaciones'], { queryParams: { id: f.id } });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
