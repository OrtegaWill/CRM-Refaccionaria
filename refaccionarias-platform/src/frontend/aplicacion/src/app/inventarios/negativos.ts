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
import { InventariosServicio } from '@nucleo/inventarios';
import type { EstadoDeNegativo, Negativo } from '@nucleo/inventarios';
import { Insignia } from '@ui';
import { ColumnaTabla, Segmentado } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';
import { AlmacenesDeInv } from './almacenes.servicio';
import { cantidad, concepto } from './comun-inv';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

/** Filtro «Estado del negativo»: los estados de la fila más «Todos» (`estado=todos`, PR 687). */
type FiltroDeEstado = EstadoDeNegativo | 'todos';
const ESTADOS: readonly { valor: FiltroDeEstado; etiqueta: string }[] = [
  { valor: 'pendiente', etiqueta: 'Pendientes' },
  { valor: 'regularizado', etiqueta: 'Regularizados' },
  { valor: 'todos', etiqueta: 'Todos' },
];

/**
 * Negativos pendientes (IT-030; SPEC-INV-001 §5.1, BR-INV-006 y DEC-044): salidas sin existencia que se autorizaron.
 * Solo se consultan: no hay ruta para regularizar a mano. La regulariza la siguiente entrada del producto en ese
 * almacén, dentro de su transacción.
 */
@Component({
  selector: 'app-negativos',
  imports: [Insignia, ListaInv, Segmentado, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Negativos pendientes"
      etiquetaTabla="Negativos"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar los negativos"
      [revision]="revision()"
      [tituloVacio]="('No hay negativos ' + textoEstado()).trim()"
      descripcionVacio="Un negativo se regulariza solo con la siguiente entrada del producto en ese almacén."
      elementos="negativos"
    >
      <div filtros class="herramientas">
        <ui-segmentado
          etiqueta="Estado del negativo"
          [opciones]="estados"
          [valor]="estado()"
          (valorChange)="cambiarEstado($event)"
        />
        <app-selector-almacen
          etiqueta="Almacén"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="almacen"
        />
      </div>
    </app-lista-inv>
    <ng-template #celdaConcepto let-n>{{ nombre(n) }}</ng-template>
    <ng-template #celdaAlmacen let-n>{{ almacenes.nombre(n.almacenId) }}</ng-template>
    <ng-template #celdaEstado let-n>
      <ui-insignia
        [tono]="n.estado === 'pendiente' ? 'advertencia' : 'correcto'"
        [texto]="n.estado === 'pendiente' ? 'Pendiente' : 'Regularizado'"
      />
    </ng-template>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Negativos {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly estado = signal<FiltroDeEstado>('pendiente');
  protected readonly almacen = signal<string | null>('');
  protected readonly revision = computed(() => `${this.estado()}|${this.almacen() ?? ''}`);
  protected readonly textoEstado = computed(() =>
    this.estado() === 'todos'
      ? ''
      : (ESTADOS.find((e) => e.valor === this.estado())?.etiqueta.toLowerCase() ?? ''),
  );
  protected nombre = concepto;

  private readonly celdaConcepto = viewChild<TemplateRef<{ $implicit: Negativo }>>('celdaConcepto');
  private readonly celdaAlmacen = viewChild<TemplateRef<{ $implicit: Negativo }>>('celdaAlmacen');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Negativo }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Negativo>[]>(() => [
    { clave: 'concepto', encabezado: 'Producto', peso: 3, plantilla: this.celdaConcepto() },
    { clave: 'almacen', encabezado: 'Almacén', peso: 2, plantilla: this.celdaAlmacen() },
    {
      clave: 'cantidad',
      encabezado: 'Cantidad',
      tipo: 'cifra',
      valor: (n) => cantidad(n.cantidad),
    },
    {
      clave: 'regularizada',
      encabezado: 'Regularizada',
      tipo: 'cifra',
      valor: (n) => cantidad(n.cantidadRegularizada),
    },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'creado', encabezado: 'Creado', valor: (n) => mostrarFecha(n.creadoEn) },
    {
      clave: 'regularizadoEn',
      encabezado: 'Regularizado el',
      valor: (n) => (n.regularizadoEn ? mostrarFecha(n.regularizadoEn) : ''),
    },
    {
      clave: 'autorizacion',
      encabezado: 'Autorización',
      valor: (n) => (n.autorizacionId ? 'Autorizado' : ''),
    },
  ]);
  protected readonly claveFila = (n: Negativo) => n.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarNegativos({ ...p, estado: this.estado(), almacenId: this.almacen() || null });

  protected cambiarEstado(v: FiltroDeEstado | null): void {
    if (v) this.estado.set(v);
  }
}
