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
import { Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla, OpcionSelector, Segmentado, Selector } from '@ui/pesados';
import { SelectorTercero } from '../compras/selector-tercero';
import { ListaInv } from '../inventarios/lista-inv';
import { aFechaIso } from '../ter-cat/comun';
import {
  DocumentoPorPagar,
  ETIQUETA_DE_POR_PAGAR,
  EstadoDePorPagar,
  PorPagarServicio,
  diasVencidos,
  importeFin,
} from './comun-fin';
import { PERMISOS_FIN } from './permisos';
import { PorPagarDetalle } from './por-pagar-detalle';

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_POR_PAGAR) as EstadoDePorPagar[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_POR_PAGAR[e],
  })),
];
type Vista = 'todos' | 'vencidos';
const VISTAS = [
  { valor: 'todos' as Vista, etiqueta: 'Todos' },
  { valor: 'vencidos' as Vista, etiqueta: 'Vencidos' },
];
const MENSAJE_FECHA = 'Escribe una fecha real con el formato AAAA-MM-DD, por ejemplo 2026-12-31.';

/** Una fecha escrita: vacía es «sin filtro»; una inválida no se consulta y se dice. */
function fechaDe(texto: string): { valida: boolean; valor: string | null } {
  const t = texto.trim();
  if (t === '') return { valida: true, valor: null };
  return aFechaIso(t) === null ? { valida: false, valor: null } : { valida: true, valor: t };
}

/**
 * Por pagar y vencimientos (SPEC-FIN-002 §5.2, US-FIN-011a y b). Lo que vence primero, primero. Saldo, vencido y días vencidos
 * los calcula el servidor: aquí no se recalculan. Se consulta con `fin.cxp.administrar` o `fin.cxp.consultar`; programar y,
 * después, pagar piden administrar. Abrir una fila muestra el documento con sus aplicaciones y su programación.
 */
import { CampoFecha } from '../administracion/compartido/campo-fecha';

@Component({
  selector: 'app-por-pagar',
  imports: [CampoFecha, Insignia, ListaInv, Segmentado, Selector, SelectorTercero],
  template: `
    <app-lista-inv
      titulo="Por pagar"
      etiquetaTabla="Documentos por pagar"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver lo que se debe a proveedores"
      [revision]="revision()"
      [habilitada]="fechasValidas()"
      mensajeSinFiltro="Corrige las fechas del filtro: AAAA-MM-DD, por ejemplo 2026-12-31."
      tituloVacio="No hay documentos con ese filtro"
      descripcionVacio="Un documento del proveedor registrado en Compras deja aquí su saldo y su vencimiento."
      varianteVacio="sin-resultados"
      elementos="documentos"
      (activar)="abrir($event)"
    >
      <div filtros class="herramientas">
        <app-selector-tercero
          combo
          todos="Todos los proveedores"
          etiqueta="Proveedor"
          rol="proveedor"
          [(valor)]="proveedorId"
        />
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
        <ui-segmentado etiqueta="Vencimiento" [opciones]="vistas" [(valor)]="vistaElegida" />
        <app-campo-fecha
          etiqueta="Vence hasta (AAAA-MM-DD)"
          [(valor)]="venceHasta"
          [error]="errorVence()"
        />
        <app-campo-fecha
          etiqueta="Programado hasta (AAAA-MM-DD)"
          [(valor)]="programadoHasta"
          [error]="errorProgramado()"
        />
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
export class PorPagar {
  private readonly api = inject(PorPagarServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpAdministrar) ||
      tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpConsultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly vistas = VISTAS;
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly estado = signal<string | null>('');
  protected readonly vistaElegida = signal<Vista | null>('todos');
  protected readonly venceHasta = signal('');
  protected readonly programadoHasta = signal('');

  private readonly vence = computed(() => fechaDe(this.venceHasta()));
  private readonly programado = computed(() => fechaDe(this.programadoHasta()));
  protected readonly errorVence = computed(() => (this.vence().valida ? null : MENSAJE_FECHA));
  protected readonly errorProgramado = computed(() =>
    this.programado().valida ? null : MENSAJE_FECHA,
  );
  protected readonly fechasValidas = computed(
    () => this.vence().valida && this.programado().valida,
  );
  protected readonly revision = computed(
    () =>
      `${this.proveedorId() ?? ''}|${this.estado() ?? ''}|${this.vistaElegida() ?? ''}|${this.vence().valor ?? ''}|${this.programado().valor ?? ''}`,
  );
  protected etiqueta = (e: EstadoDePorPagar) => ETIQUETA_DE_POR_PAGAR[e];

  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: DocumentoPorPagar }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<DocumentoPorPagar>[]>(() => [
    { clave: 'proveedor', encabezado: 'Proveedor', valor: (d) => d.proveedor.nombre },
    {
      clave: 'folio',
      encabezado: 'Folio del proveedor',
      tipo: 'codigo',
      valor: (d) => d.folioProveedor,
    },
    { clave: 'fecha', encabezado: 'Fecha', valor: (d) => d.fechaDocumento.slice(0, 10) },
    { clave: 'vence', encabezado: 'Vence', valor: (d) => d.vence.slice(0, 10) },
    {
      clave: 'programada',
      encabezado: 'Programado',
      valor: (d) => d.fechaProgramada?.slice(0, 10) ?? '',
    },
    {
      clave: 'importe',
      encabezado: 'Importe',
      tipo: 'cifra',
      valor: (d) => importeFin(d.importe, d.moneda),
    },
    {
      clave: 'saldo',
      encabezado: 'Saldo',
      tipo: 'cifra',
      valor: (d) => importeFin(d.saldo, d.moneda),
    },
    {
      clave: 'dias',
      encabezado: 'Vencido hace',
      tipo: 'cifra',
      valor: (d) => (d.estado === 'abierto' ? diasVencidos(d.diasVencido) : ''),
    },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
  ]);
  protected readonly claveFila = (d: DocumentoPorPagar) => d.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listar({
      ...p,
      proveedorId: this.proveedorId() || null,
      estado: (this.estado() as EstadoDePorPagar) || null,
      vencidos: this.vistaElegida() === 'vencidos' ? true : null,
      venceHasta: this.vence().valor,
      programadoHasta: this.programado().valor,
    });

  protected abrir(d: DocumentoPorPagar): void {
    this.superposicion.abrirPanel<boolean, { id: string }>(PorPagarDetalle, {
      titulo: `Documento ${d.folioProveedor}`,
      datos: { id: d.id },
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }
}
