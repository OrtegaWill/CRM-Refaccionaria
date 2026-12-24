import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import { ComprasServicio } from '@nucleo/compras';
import type { Compra, EstadoDeCompra } from '@nucleo/compras';
import { Boton, Campo, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla, OpcionSelector, Segmentado, Selector } from '@ui/pesados';
import { sumar } from '@nucleo/comun/decimal';
import { cantidad, importe } from '../inventarios/comun-inv';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { CompraDetalle } from './compra-detalle';
import { CompraFormulario } from './compra-formulario';
import { IndicadoresCompras } from './indicadores-compras';
import { ETIQUETA_DE_COMPRA, TONO_DE_COMPRA } from './comun-com';
import { PERMISOS_COM } from './permisos';

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_COMPRA) as EstadoDeCompra[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_COMPRA[e],
  })),
];

type Vista = 'todas' | 'pendientes';
const VISTAS = [
  { valor: 'todas' as Vista, etiqueta: 'Todas' },
  { valor: 'pendientes' as Vista, etiqueta: 'Pendientes de recibir' },
];

/**
 * Compras directas (IT-038; SPEC-COM-001 §5.1, FR-COM-002 y FR-COM-003). Lista con filtros y la vista «pendientes de recibir»
 * (de la más antigua a la más reciente), el alta de una compra y su seguimiento. Registrar y recibir tienen su propio permiso:
 * el almacenista recibe sin ver costos; el comprador captura y ve. El total aparece solo con `cat.costo.consultar`.
 */
@Component({
  selector: 'app-compras',
  imports: [Boton, Campo, IndicadoresCompras, Insignia, ListaInv, Segmentado, Selector],
  template: `
    <app-lista-inv
      titulo="Compras"
      etiquetaTabla="Compras"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver compras"
      [revision]="revision()"
      tituloVacio="No hay compras con ese filtro"
      descripcionVacio="Una compra registra lo que se le pide a un proveedor; la recepción mete al inventario lo que de verdad llegó."
      elementos="compras"
      (activar)="ver($event)"
    >
      <app-indicadores-compras indicadores />
      @if (puedeRegistrar()) {
        <button encabezado uiBoton type="button" variante="primario" data-nuevo (click)="nueva()">
          Registrar compra
        </button>
      }
      <div filtros class="herramientas">
        <ui-segmentado etiqueta="Vista" [opciones]="vistas" [(valor)]="vistaElegida" />
        <ui-campo etiqueta="Folio" [(valor)]="folio" />
        <ui-campo etiqueta="Documento del proveedor" [(valor)]="documento" />
        @if (vista() === 'todas') {
          <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
        }
      </div>
    </app-lista-inv>
    <ng-template #celdaFolio let-c>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Ver compra ' + c.folio"
        (click)="ver(c)"
      >
        {{ c.folio }}
      </button>
    </ng-template>
    <ng-template #celdaEstado let-c>
      <ui-insignia [tono]="tono(c.estado)" [texto]="etiqueta(c.estado)" />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Compras {
  private readonly api = inject(ComprasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);

  private permiso = (p: string) => computed(() => tienePermiso(this.sesion.permisos(), p));
  private readonly puedeCompra = this.permiso(PERMISOS_COM.compra);
  private readonly puedeRecibir = this.permiso(PERMISOS_COM.recibir);
  private readonly conCosto = this.permiso(PERMISOS_COM.costo);
  /** Capturar una compra pide además el costo: es parte de la compra y quien no lo ve no lo escribe. */
  protected readonly puedeRegistrar = computed(() => this.puedeCompra() && this.conCosto());
  protected readonly puedeVer = computed(() => this.puedeCompra() || this.puedeRecibir());
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly vistas = VISTAS;
  protected readonly vistaElegida = signal<Vista | null>('todas');
  protected readonly vista = computed<Vista>(() => this.vistaElegida() ?? 'todas');
  protected readonly estado = signal<string | null>('');
  protected readonly folio = signal('');
  protected readonly documento = signal('');
  protected readonly revision = computed(
    () =>
      `${this.vista()}|${this.estado() ?? ''}|${this.folio().trim()}|${this.documento().trim()}`,
  );
  protected etiqueta = (e: EstadoDeCompra) => ETIQUETA_DE_COMPRA[e];
  protected tono = (e: EstadoDeCompra) => TONO_DE_COMPRA[e];

  private readonly celdaFolio = viewChild<TemplateRef<{ $implicit: Compra }>>('celdaFolio');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Compra }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Compra>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', plantilla: this.celdaFolio() },
    { clave: 'proveedor', encabezado: 'Proveedor', peso: 3, valor: (c) => c.proveedor.nombre },
    { clave: 'documento', encabezado: 'Documento', valor: (c) => c.documentoProveedor },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    {
      clave: 'pendiente',
      encabezado: 'Piezas pendientes',
      tipo: 'cifra',
      valor: (c) => cantidad(c.lineas.reduce((n, l) => sumar(n, l.pendiente), 0)),
    },
    ...(this.conCosto()
      ? [
          {
            clave: 'total',
            encabezado: 'Total sin IVA',
            tipo: 'cifra' as const,
            valor: (c: Compra) =>
              c.importeTotal === undefined ? '' : importe(c.importeTotal, c.moneda),
          },
        ]
      : []),
    { clave: 'creadoEn', encabezado: 'Registrada', valor: (c) => mostrarFecha(c.creadoEn) },
  ]);
  protected readonly claveFila = (c: Compra) => c.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarCompras({
      ...p,
      ...(this.vista() === 'pendientes'
        ? { pendientesDeRecibir: true }
        : { estado: (this.estado() as EstadoDeCompra) || null }),
      folio: this.folio().trim() || null,
      documentoProveedor: this.documento().trim() || null,
    });

  protected async nueva(): Promise<void> {
    if (!this.puedeRegistrar()) return;
    const ref = this.superposicion.abrirPanel<Compra | false>(CompraFormulario, {
      titulo: 'Registrar compra',
      ancho: 'amplio',
    });
    // Se relee aunque cierre sin compra: «ya estaba registrada» o una consulta pueden cerrar así con la compra ya guardada.
    await firstValueFrom(ref.cerrado);
    this.lista()?.recargar();
  }

  protected async ver(c: Compra): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, { id: string }>(CompraDetalle, {
      titulo: `Compra ${c.folio}`,
      datos: { id: c.id },
      ancho: 'amplio',
    });
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }
}
