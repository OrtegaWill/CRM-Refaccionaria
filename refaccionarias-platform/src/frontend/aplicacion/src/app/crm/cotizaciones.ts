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
import {
  CrmServicio,
  type TipoDeInteraccion,
  type VencimientoDeTarea,
  type ErrorDeApi,
  type FilaDeSeguimiento,
  type FuenteDeSeguimiento,
  type VistaDeSeguimiento,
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
import { PanelDeRegistro, type DatosDelPanelDeRegistro } from './panel-registro';
import { PERMISOS_CRM, puedeLeerCrm } from './permisos';
import { SelectorResponsable } from './selector-responsable';

/**
 * Cotizaciones para dar seguimiento (SPEC-CRM-001 §6.1, puntos 5 y 10): abiertas, por vencer y vencidas, con su
 * último seguimiento y la tarea abierta de cualquiera. CRM consulta y enlaza; nunca cambia una cotización
 * (BR-CRM-004): convertir, perder o rehacer se hace en «Abrir cotización». `porVencer` y `estado` los da el servidor.
 * Sin fuentes (`fuentes: []`) no es un error: la lista queda vacía.
 */
@Component({
  selector: 'app-crm-cotizaciones',
  imports: [
    AjusteFilas,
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
        <h2 id="titulo-cotizaciones">Cotizaciones</h2>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver el seguimiento">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <ui-segmentado
            etiqueta="Vista de cotizaciones"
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
              etiqueta="Vendedor"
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
          <div class="contenedor-tabla" uiAjusteFilas [class.ajustada]="filas.ajustar()">
            <ui-tabla
              [ajustar]="filas.ajustar()"
              etiqueta="Cotizaciones"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              [tituloVacio]="
                hayFiltro() ? 'Nada coincide. Quite filtros.' : 'No hay cotizaciones por vencer.'
              "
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
            elementos="cotizaciones"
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
            data-registrar
            [attr.aria-label]="'Registrar seguimiento de ' + f.folio"
            (click)="registrar(f)"
          >
            Registrar seguimiento
          </button>
        }
        @if (puedeAbrirCotizacion()) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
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
    { valor: 'abiertos' as VistaDeSeguimiento, etiqueta: 'Abiertas' },
    { valor: 'porVencer' as VistaDeSeguimiento, etiqueta: 'Por vencer' },
    { valor: 'vencidos' as VistaDeSeguimiento, etiqueta: 'Vencidas' },
  ];
  protected readonly vista = signal<VistaDeSeguimiento>('abiertos');
  protected readonly tipo = signal<string | null>(null);
  protected readonly responsableId = signal<string | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly datos = signal<readonly FilaDeSeguimiento[]>([]);
  protected readonly fuentes = signal<readonly FuenteDeSeguimiento[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);

  protected readonly opcionesDeFuente = computed(() =>
    this.fuentes().map((f) => ({ valor: f.tipo, etiqueta: f.titulo })),
  );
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
  protected readonly columnas = computed<ColumnaTabla<FilaDeSeguimiento>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', peso: 3, plantilla: this.celdaFolio() },
    { clave: 'cliente', encabezado: 'Cliente', peso: 2, valor: (f) => f.tercero.nombre },
    {
      clave: 'importe',
      encabezado: 'Importe',
      tipo: 'cifra',
      valor: (f) => formatearMoneda(f.importe, f.moneda),
    },
    {
      clave: 'vigencia',
      encabezado: 'Vigencia',
      tipo: 'codigo',
      valor: (f) => fechaCorta(f.vigenteHasta),
    },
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

  protected cambiarVista(v: VistaDeSeguimiento | null): void {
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

  protected abrirCotizacion(f: FilaDeSeguimiento): void {
    void this.router.navigate(['/ventas/cotizaciones'], { queryParams: { id: f.id } });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
