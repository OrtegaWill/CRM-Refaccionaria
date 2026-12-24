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
import { CampoFecha, validarPeriodo } from '../administracion/compartido/campo-fecha';
import { SesionServicio, tienePermiso } from '@nucleo';
import { formatearImporte } from '@nucleo/comun/importe';
import { FiscalServicio } from '@nucleo/fiscal';
import type { Comprobante, EstadoDeComprobante, TipoDeComprobante } from '@nucleo/fiscal';
import { Aviso, Boton, Campo, Insignia, SuperposicionServicio } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import {
  ESTADOS_DE_COMPROBANTE,
  INTERVALOS_FISCALES,
  TIPOS_DE_COMPROBANTE,
  repetir,
} from './comprobante-comun';
import { abrirComprobanteFiscal } from './comprobante-panel';
import { PERMISOS_FIS } from './permisos';
import { ReintentoDeNotaServicio } from './reintentar-nota';

const OPCIONES_DE_ESTADO: readonly OpcionSelector<EstadoDeComprobante | ''>[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ESTADOS_DE_COMPROBANTE) as EstadoDeComprobante[]).map((valor) => ({
    valor,
    etiqueta: ESTADOS_DE_COMPROBANTE[valor].texto,
  })),
];

const OPCIONES_DE_TIPO: readonly OpcionSelector<TipoDeComprobante | ''>[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(TIPOS_DE_COMPROBANTE) as TipoDeComprobante[]).map((valor) => ({
    valor,
    etiqueta: TIPOS_DE_COMPROBANTE[valor],
  })),
];

/**
 * Facturas de la sucursal (IT-091; SPEC-FIS-001 §6.1 puntos 6 y 17): filtros, insignia con texto por estado, «Requiere
 * atención» arriba, detalle en panel y descarga del XML. Se vuelve a leer cada 60 segundos. Solo consulta.
 */
@Component({
  selector: 'app-facturas',
  imports: [Aviso, Boton, Campo, Insignia, ListaInv, Selector, CampoFecha],
  template: `
    <app-lista-inv
      titulo="Facturas"
      etiquetaTabla="Facturas"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar las facturas"
      [revision]="revision()"
      [habilitada]="fechasValidas()"
      [mensajeSinFiltro]="periodo().aviso"
      [tituloVacio]="conFiltros() ? 'Sin resultados con esos filtros' : 'Todavía no hay facturas'"
      [descripcionVacio]="
        conFiltros() ? 'Cambia los filtros.' : 'Se factura desde el cobro o desde la venta.'
      "
      [varianteVacio]="conFiltros() ? 'sin-resultados' : 'sin-datos'"
      elementos="comprobantes"
      (activar)="ver($event)"
    >
      <div filtros class="herramientas">
        <ui-campo etiqueta="Folio, venta, RFC, nombre o folio fiscal" [(valor)]="q" />
        <ui-selector
          etiqueta="Tipo"
          [opciones]="tipos"
          [valor]="tipo()"
          (valorChange)="tipo.set($any($event) ?? '')"
        />
        <ui-selector
          etiqueta="Estado"
          [opciones]="estados"
          [valor]="estado()"
          (valorChange)="estado.set($any($event) ?? '')"
        />
        <app-campo-fecha
          etiqueta="Desde (AAAA-MM-DD)"
          [(valor)]="desde"
          [error]="periodo().desde"
        />
        <app-campo-fecha
          etiqueta="Hasta (AAAA-MM-DD)"
          [(valor)]="hasta"
          [error]="periodo().hasta"
        />
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-solo-atencion
            [checked]="soloAtencion()"
            (change)="soloAtencion.set($any($event.target).checked)"
          />
          Solo las que requieren atención
        </label>
        @if (puedeEmitir()) {
          <label class="casilla-fila">
            <input
              class="casilla"
              type="checkbox"
              data-por-rehacer
              [checked]="porRehacer()"
              (change)="porRehacer.set($any($event.target).checked)"
            />
            Notas por rehacer
          </label>
        }
      </div>
      @if (conAtencion() > 0 && !soloAtencion()) {
        <ui-aviso tono="peligro" titulo="Requiere atención" data-aviso-atencion>
          Comprobantes que requieren atención: {{ conAtencion() }}.
          <button uiBoton type="button" (click)="soloAtencion.set(true)">Verlos</button>
        </ui-aviso>
      }
    </app-lista-inv>
    <ng-template #celdaEstado let-c>
      <ui-insignia [tono]="tonoDe(c)" [texto]="textoDe(c)" />
      @if (c.requiereAtencion) {
        <ui-insignia tono="peligro" texto="Requiere atención" />
      }
    </ng-template>
    <ng-template #celdaAcciones let-c>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        [attr.aria-label]="'Ver comprobante ' + c.serie + c.folio"
        (click)="ver(c)"
      >
        Ver
      </button>
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Facturas {
  private readonly api = inject(FiscalServicio);
  private readonly reintentos = inject(ReintentoDeNotaServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Comprobante }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: Comprobante }>>('celdaAcciones');

  protected readonly tipos = OPCIONES_DE_TIPO;
  protected readonly estados = OPCIONES_DE_ESTADO;
  protected readonly q = signal('');
  protected readonly tipo = signal<TipoDeComprobante | ''>('');
  protected readonly estado = signal<EstadoDeComprobante | ''>('');
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly soloAtencion = signal(false);
  protected readonly porRehacer = signal(false);
  protected readonly conAtencion = signal(0);
  protected readonly puedeEmitir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIS.emitir),
  );

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIS.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  /** Fechas (pedido de Will, 2026-12): reales y en orden; el error va junto al campo y con error no se consulta. */
  protected readonly periodo = computed(() => validarPeriodo(this.desde(), this.hasta()));
  protected readonly fechasValidas = computed(() => this.periodo().valido);
  protected readonly conFiltros = computed(
    () =>
      !!(this.q().trim() || this.tipo() || this.estado() || this.desde() || this.hasta()) ||
      this.soloAtencion() ||
      this.porRehacer(),
  );
  protected readonly revision = computed(() =>
    JSON.stringify([
      this.q(),
      this.tipo(),
      this.estado(),
      this.desde(),
      this.hasta(),
      this.soloAtencion(),
      this.porRehacer(),
    ]),
  );

  protected readonly columnas = computed(() => [
    { clave: 'folio', encabezado: 'Folio', valor: (c: Comprobante) => c.serie + c.folio },
    { clave: 'tipo', encabezado: 'Tipo', valor: (c: Comprobante) => TIPOS_DE_COMPROBANTE[c.tipo] },
    {
      clave: 'receptor',
      encabezado: 'Receptor',
      peso: 2,
      valor: (c: Comprobante) => c.receptor.nombre,
    },
    {
      clave: 'venta',
      encabezado: 'Venta',
      valor: (c: Comprobante) => c.documentos.map((d) => d.folio).join(', '),
    },
    {
      clave: 'total',
      encabezado: 'Total',
      tipo: 'cifra' as const,
      valor: (c: Comprobante) => formatearImporte(c.total, c.moneda),
    },
    { clave: 'estado', encabezado: 'Estado', peso: 2, plantilla: this.celdaEstado() },
    {
      clave: 'fecha',
      encabezado: 'Solicitada',
      valor: (c: Comprobante) => mostrarFecha(c.creadoEn),
    },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (c: Comprobante) => c.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) => {
    const filtros = {
      ...p,
      q: this.q().trim(),
      tipo: this.tipo(),
      estado: this.estado(),
      ...(this.soloAtencion() ? { requiereAtencion: true } : {}),
      ...(this.desde().trim() ? { desde: this.desde().trim() } : {}),
      ...(this.hasta().trim() ? { hasta: this.hasta().trim() } : {}),
    };
    return this.porRehacer()
      ? this.reintentos.listarPorRehacer(filtros)
      : this.api.listarComprobantes(filtros);
  };

  constructor() {
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.contarAtencion());
    });
    const detener = repetir(
      inject(INTERVALOS_FISCALES).lista,
      () => this.puedeVer() && this.fechasValidas(),
      async () => {
        this.lista()?.recargar();
        await this.contarAtencion();
      },
    );
    inject(DestroyRef).onDestroy(detener);
  }

  protected tonoDe(c: Comprobante) {
    return ESTADOS_DE_COMPROBANTE[c.estado].tono;
  }

  protected textoDe(c: Comprobante) {
    return ESTADOS_DE_COMPROBANTE[c.estado].texto;
  }

  protected ver(c: Comprobante): void {
    abrirComprobanteFiscal(this.superposicion, c.id).cerrado.subscribe(() => {
      this.lista()?.recargar();
      void this.contarAtencion();
    });
  }

  private async contarAtencion(): Promise<void> {
    const r = await this.api.listarComprobantes({ pagina: 1, tamano: 1, requiereAtencion: true });
    if (r.ok) this.conAtencion.set(r.valor.total);
  }
}
