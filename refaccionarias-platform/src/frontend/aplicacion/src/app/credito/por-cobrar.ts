import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { FinanzasServicio } from '@nucleo/finanzas';
import type { DocumentoPorCobrar, EstadoDeDocumento } from '@nucleo/finanzas';
import { Insignia } from '@ui';
import { ColumnaTabla, OpcionSelector, Segmentado, Selector } from '@ui/pesados';
import { SelectorTercero } from '../compras/selector-tercero';
import { ListaInv } from '../inventarios/lista-inv';
import { ETIQUETA_DE_DOCUMENTO, diasVencidos, importeFin, marcaDeSaldoInicial } from './comun-fin';
import { PERMISOS_FIN } from './permisos';

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_DOCUMENTO) as EstadoDeDocumento[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_DOCUMENTO[e],
  })),
];
type Vista = 'todos' | 'vencidos';
const VISTAS = [
  { valor: 'todos' as Vista, etiqueta: 'Todos' },
  { valor: 'vencidos' as Vista, etiqueta: 'Vencidos' },
];

/**
 * Documentos por cobrar (IT-038; SPEC-FIN-001 §5.1, FR-FIN-003). Lo más antiguo primero, por vencimiento. El saldo y los días
 * vencidos los calcula el servidor. Con `fin.credito.administrar` se listan los de todos los clientes; con solo
 * `fin.abono.registrar` (la caja) se pide siempre el cliente (duda T7): sin él no se consulta nada y la pantalla lo dice.
 */
import { IndicadoresCredito } from './indicadores-credito';

@Component({
  selector: 'app-por-cobrar',
  imports: [IndicadoresCredito, Insignia, ListaInv, Segmentado, Selector, SelectorTercero],
  template: `
    <app-lista-inv
      titulo="Por cobrar"
      etiquetaTabla="Documentos por cobrar"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver lo que se debe"
      [revision]="revision()"
      [habilitada]="habilitada()"
      mensajeSinFiltro="Elige primero al cliente: con tu permiso solo se consulta lo de un cliente a la vez."
      tituloVacio="No hay documentos con ese filtro"
      descripcionVacio="Una venta a crédito deja un documento por cobrar con su vencimiento."
      varianteVacio="sin-resultados"
      elementos="documentos"
    >
      <app-indicadores-credito indicadores />
      <div filtros class="herramientas">
        <app-selector-tercero
          combo
          todos="Todos los clientes"
          etiqueta="Cliente"
          rol="cliente"
          [(valor)]="clienteId"
        />
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
        <ui-segmentado etiqueta="Vencimiento" [opciones]="vistas" [(valor)]="vistaElegida" />
      </div>
    </app-lista-inv>
    <ng-template #celdaEstado let-d>
      <ui-insignia
        [tono]="d.estado === 'abierto' ? (d.vencido ? 'peligro' : 'informacion') : 'neutra'"
        [texto]="d.estado === 'abierto' && d.vencido ? 'Vencido' : etiqueta(d.estado)"
      />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PorCobrar {
  private readonly api = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);

  private permiso = (p: string) => computed(() => tienePermiso(this.sesion.permisos(), p));
  private readonly general = this.permiso(PERMISOS_FIN.credito);
  private readonly cajero = this.permiso(PERMISOS_FIN.abono);
  protected readonly puedeVer = computed(() => this.general() || this.cajero());
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly vistas = VISTAS;
  protected readonly clienteId = signal<string | null>(null);
  protected readonly estado = signal<string | null>('');
  protected readonly vistaElegida = signal<Vista | null>('todos');
  /** Sin `fin.credito.administrar` el cliente es obligatorio. */
  protected readonly habilitada = computed(() => this.general() || !!this.clienteId());
  protected readonly revision = computed(
    () => `${this.clienteId() ?? ''}|${this.estado() ?? ''}|${this.vistaElegida() ?? ''}`,
  );
  protected etiqueta = (e: EstadoDeDocumento) => ETIQUETA_DE_DOCUMENTO[e];

  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: DocumentoPorCobrar }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<DocumentoPorCobrar>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', valor: (d) => d.folio },
    { clave: 'origen', encabezado: 'Origen', valor: (d) => marcaDeSaldoInicial(d, d.folio) },
    { clave: 'fecha', encabezado: 'Fecha', valor: (d) => d.fechaDocumento.slice(0, 10) },
    { clave: 'vence', encabezado: 'Vence', valor: (d) => d.vence.slice(0, 10) },
    { clave: 'importe', encabezado: 'Importe', tipo: 'cifra', valor: (d) => importeFin(d.importe) },
    { clave: 'saldo', encabezado: 'Saldo', tipo: 'cifra', valor: (d) => importeFin(d.saldo) },
    {
      clave: 'dias',
      encabezado: 'Vencido hace',
      tipo: 'cifra',
      valor: (d) => (d.estado === 'abierto' ? diasVencidos(d.diasVencido) : ''),
    },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
  ]);
  protected readonly claveFila = (d: DocumentoPorCobrar) => d.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarPorCobrar({
      ...p,
      terceroId: this.clienteId() || null,
      estado: (this.estado() as EstadoDeDocumento) || null,
      vencidos: this.vistaElegida() === 'vencidos' ? true : null,
    });
}
