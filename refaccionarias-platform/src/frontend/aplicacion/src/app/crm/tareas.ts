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
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import {
  CrmServicio,
  type VencimientoDeTarea,
  PendientesCrmServicio,
  type ErrorDeApi,
  type Tarea,
} from '@nucleo/crm';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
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
import { SITUACION, fechaCorta } from './etiquetas';
import { PanelDeNuevaTarea } from './panel-nueva-tarea';
import { PanelDeTarea } from './panel-tarea';
import { SelectorResponsable } from './selector-responsable';
import { PERMISOS_CRM, puedeLeerCrm } from './permisos';

type Estado = 'abierta' | 'cerrada' | 'todos';
type Vencimiento = 'vencida' | 'hoy' | 'porVencer' | 'todas';

/**
 * «Mis tareas» y «Equipo» (SPEC-CRM-001 §6.1, puntos 5 y 10). Una sola pantalla: `data.alcance` de la ruta dice si es
 * `mias` o `equipo`. El equipo exige `crm.actividad.consultar_todas`.
 * - La situación (`vencimiento`) y los números de cada filtro los da el servidor; aquí no se calcula ninguno.
 * - Un error nunca se pinta como lista vacía ni como cero.
 * - Las respuestas que llegan fuera de orden no pisan a la última consulta.
 */
import { IndicadoresSeguimiento } from './indicadores-seguimiento';

@Component({
  selector: 'app-crm-tareas',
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
    SelectorResponsable,
    Tabla,
  ],
  template: `
    <section class="pagina" [attr.aria-labelledby]="'titulo-tareas'">
      <header class="encabezado">
        <h2 id="titulo-tareas">{{ equipo ? 'Equipo' : 'Mis tareas' }}</h2>
        @if (puedeEscribir()) {
          <button uiBoton type="button" variante="primario" data-nueva-tarea (click)="nueva()">
            Nueva tarea
          </button>
        }
      </header>

      @if (errorDePedido(); as e) {
        <ui-aviso tono="peligro" data-error-pedido>{{ e.mensaje }}</ui-aviso>
      }

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver las tareas">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (!equipo) {
          <app-indicadores-seguimiento />
        }
        <div class="herramientas">
          <ui-segmentado
            etiqueta="Estado de las tareas"
            [opciones]="opcionesDeEstado"
            [valor]="estado()"
            (valorChange)="cambiarEstado($event)"
          />
          @if (estado() === 'abierta') {
            <ui-segmentado
              etiqueta="Situación"
              [opciones]="opcionesDeSituacion()"
              [valor]="vencimiento()"
              (valorChange)="cambiarVencimiento($event)"
            />
          }
          @if (equipo) {
            <!-- Buscar responsables exige registrar (IT-078): quien solo consulta no tiene el selector. -->
            @if (puedeEscribir()) {
              <app-selector-responsable
                etiqueta="Responsable"
                combo
                todos="Todas las personas"
                marcador="Todas las personas"
                [valor]="responsableId()"
                [deshabilitado]="sinResponsable()"
                (valorChange)="cambiarResponsable($event)"
              />
            }
            <!-- SPEC-CRM-001 §6.1 punto 5 (H-7): «sinResponsable» solo aplica a tareas abiertas. -->
            @if (estado() === 'abierta') {
              <label class="casilla-fila">
                <input
                  class="casilla"
                  type="checkbox"
                  data-sin-responsable
                  [checked]="sinResponsable()"
                  (change)="cambiarSinResponsable($any($event.target).checked)"
                />
                Sin responsable activo
              </label>
            }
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
              etiqueta="Tareas"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [tituloVacio]="hayFiltro() ? 'Nada coincide. Quite filtros.' : textoVacio()"
              [varianteVacio]="hayFiltro() ? 'sin-resultados' : 'sin-datos'"
              [accionVacio]="hayFiltro() ? 'Quitar filtros' : ''"
              (accionVacioElegida)="quitarFiltros()"
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="tareas"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaSituacion let-t>
        @if (t.vencimiento; as v) {
          <ui-insignia [tono]="situacionDe(v).tono" [texto]="situacionDe(v).texto" />
        } @else {
          <ui-insignia tono="neutra" texto="Cerrada" />
        }
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Tareas {
  private readonly api = inject(CrmServicio);
  private readonly pendientes = inject(PendientesCrmServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly ruta = inject(ActivatedRoute);
  /** `?id=` de la dirección: el aviso «Ir al origen» (IT-634). Cada aviso se atiende una vez, aunque ya se esté aquí. */
  private readonly idEnDireccion = toSignal(this.ruta.queryParamMap.pipe(map((p) => p.get('id'))), {
    initialValue: null,
  });
  private atendido: string | null = null;
  protected readonly equipo =
    (inject(ActivatedRoute).snapshot.data as { alcance?: string }).alcance === 'equipo';

  protected readonly filas = inject(FilasServicio);
  protected readonly situacionDe = (v: VencimientoDeTarea) => SITUACION[v];
  protected readonly sinPermiso = computed(
    () =>
      this.sesion.permisosListos() &&
      !(this.equipo
        ? tienePermiso(this.sesion.permisos(), PERMISOS_CRM.consultarTodas)
        : puedeLeerCrm(this.sesion.permisos())),
  );
  protected readonly puedeEscribir = computed(
    () =>
      this.sesion.permisosListos() && tienePermiso(this.sesion.permisos(), PERMISOS_CRM.registrar),
  );
  protected readonly puedeVer = computed(
    () =>
      this.sesion.permisosListos() &&
      (this.equipo
        ? tienePermiso(this.sesion.permisos(), PERMISOS_CRM.consultarTodas)
        : puedeLeerCrm(this.sesion.permisos())),
  );

  protected readonly estado = signal<Estado>('abierta');
  protected readonly vencimiento = signal<Vencimiento>('todas');
  protected readonly responsableId = signal<string | null>(null);
  protected readonly sinResponsable = signal(false);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly datos = signal<readonly Tarea[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  /** Lo que devolvió el servidor al pedir el registro del aviso (p. ej. 404): se dice aquí, sin panel. */
  protected readonly errorDePedido = signal<ErrorDeApi | null>(null);

  protected readonly opcionesDeEstado = [
    { valor: 'abierta' as Estado, etiqueta: 'Abiertas' },
    { valor: 'cerrada' as Estado, etiqueta: 'Cerradas' },
    { valor: 'todos' as Estado, etiqueta: 'Todas' },
  ];
  /** Los números salen del servidor (`/pendientes`); si no llegaron, no se pone ninguno: nunca un cero por un error. */
  protected readonly opcionesDeSituacion = computed(() => {
    const p = this.equipo ? null : this.pendientes.datos();
    const con = (t: string, n: number | undefined) => (n === undefined ? t : `${t} (${n})`);
    return [
      { valor: 'vencida' as Vencimiento, etiqueta: con('Vencidas', p?.vencidas) },
      { valor: 'hoy' as Vencimiento, etiqueta: con('Hoy', p?.paraHoy) },
      { valor: 'porVencer' as Vencimiento, etiqueta: con('Por vencer', p?.porVencer) },
      { valor: 'todas' as Vencimiento, etiqueta: 'Todas las abiertas' },
    ];
  });
  protected readonly hayFiltro = computed(
    () =>
      this.vencimiento() !== 'todas' ||
      this.estado() !== 'abierta' ||
      this.responsableId() !== null ||
      this.sinResponsable(),
  );
  protected readonly textoVacio = computed(() =>
    this.estado() === 'cerrada'
      ? 'No hay tareas cerradas.'
      : this.estado() === 'todos'
        ? 'No hay tareas.'
        : 'No tiene tareas pendientes.',
  );

  private readonly celdaSituacion = viewChild<TemplateRef<{ $implicit: Tarea }>>('celdaSituacion');
  protected readonly columnas = computed<ColumnaTabla<Tarea>[]>(() => [
    {
      clave: 'fecha',
      encabezado: 'Fecha',
      tipo: 'codigo',
      valor: (t) => fechaCorta(t.fechaCompromiso),
    },
    { clave: 'asunto', encabezado: 'Asunto', peso: 3 },
    { clave: 'cliente', encabezado: 'Cliente', peso: 2, valor: (t) => t.tercero.nombre },
    ...(this.equipo
      ? [
          {
            clave: 'responsable',
            encabezado: 'Responsable',
            peso: 2,
            valor: (t: Tarea) => t.responsable.nombre,
          },
        ]
      : []),
    {
      clave: 'relacionado',
      encabezado: 'Relacionado',
      tipo: 'codigo',
      valor: (t) => t.relacionado?.folio ?? '',
    },
    { clave: 'situacion', encabezado: 'Situación', peso: 2, plantilla: this.celdaSituacion() },
  ]);
  protected readonly claveFila = (t: Tarea) => t.id;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      const id = this.idEnDireccion();
      if (id === null) {
        this.atendido = null;
        return;
      }
      if (id === this.atendido || !this.puedeVer()) return;
      this.atendido = id;
      untracked(() => void this.abrirPedido(id));
    });
    effect(() => {
      if (this.puedeVer()) {
        untracked(() => {
          void this.cargar();
          void this.cargarContadores();
        });
      }
    });
  }

  private async cargarContadores(): Promise<void> {
    if (!this.equipo) await this.pendientes.refrescar();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const v = this.vencimiento();
    const r = await this.api.listarTareas({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      alcance: this.equipo ? 'equipo' : 'mias',
      estado: this.estado(),
      ...(this.estado() === 'abierta' && v !== 'todas' ? { vencimiento: v } : {}),
      ...(this.equipo && this.responsableId() ? { responsableId: this.responsableId()! } : {}),
      ...(this.equipo && this.sinResponsable() ? { sinResponsable: true } : {}),
    });
    // Una respuesta vieja que llega tarde no pisa a la última consulta.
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

  private recargar(): void {
    this.pagina.set(1);
    void this.cargar();
  }

  protected cambiarEstado(v: Estado | null): void {
    if (!v || v === this.estado()) return;
    this.estado.set(v);
    if (v !== 'abierta') this.sinResponsable.set(false);
    this.recargar();
  }

  protected cambiarVencimiento(v: Vencimiento | null): void {
    if (!v || v === this.vencimiento()) return;
    this.vencimiento.set(v);
    this.recargar();
  }

  protected cambiarResponsable(v: string | null): void {
    if (v === this.responsableId()) return;
    this.responsableId.set(v);
    this.recargar();
  }

  protected cambiarSinResponsable(v: boolean): void {
    this.sinResponsable.set(v);
    if (v) this.responsableId.set(null);
    this.recargar();
  }

  protected quitarFiltros(): void {
    this.estado.set('abierta');
    this.vencimiento.set('todas');
    this.responsableId.set(null);
    this.sinResponsable.set(false);
    this.recargar();
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected async nueva(): Promise<void> {
    const ref = this.superposicion.abrirPanel<Tarea, object>(PanelDeNuevaTarea, {
      titulo: 'Nueva tarea',
      datos: {},
    });
    if (await firstValueFrom(ref.cerrado)) this.recargar();
  }

  protected async abrir(t: Tarea): Promise<void> {
    const ref = this.superposicion.abrirPanel<Tarea, { tarea: Tarea }>(PanelDeTarea, {
      titulo: 'Tarea',
      datos: { tarea: t },
    });
    const r = await firstValueFrom(ref.cerrado);
    // Algo cambió (cerrar, corregir o reasignar): se vuelve a pedir lo que el servidor dice ahora.
    if (r) this.recargar();
  }

  /** Abre el panel del aviso: la tarea se pide por su id, esté o no en la página (IT-634). */
  private async abrirPedido(id: string): Promise<void> {
    this.errorDePedido.set(null);
    this.quitarIdDeLaDireccion();
    const r = await this.api.obtenerTarea(id);
    if (!r.ok) {
      this.errorDePedido.set(r.error);
      return;
    }
    await this.abrir(r.valor);
  }

  /** Quita el `id` de la dirección: así recargar no lo repite y el mismo aviso vuelve a abrir (IT-634, D1). */
  private quitarIdDeLaDireccion(): void {
    const arbol = this.router.parseUrl(this.router.url);
    if (!('id' in arbol.queryParams)) return;
    delete arbol.queryParams['id'];
    void this.router.navigateByUrl(arbol, { replaceUrl: true });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
