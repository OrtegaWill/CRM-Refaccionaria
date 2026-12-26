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
import type { RenglonSinMovimiento } from '@nucleo/inventarios';
import { Boton, Campo } from '@ui';
import { ColumnaTabla } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';
import { AlmacenesDeInv } from './almacenes.servicio';
import { cantidad, costoUnitario, importe } from './comun-inv';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

/**
 * Productos sin movimiento (IT-030; SPEC-INV-002 §5.1, FR-INV-015). **Los días los decide el negocio** (duda N5, DEC-127
 * punto 6): la pantalla no propone ningún valor ni consulta hasta que se escribe uno mayor que cero. Solo productos con
 * existencia mayor que cero. El costo promedio y el valor aparecen solo con `cat.costo.consultar`.
 */
@Component({
  selector: 'app-sin-movimiento',
  imports: [Boton, Campo, ListaInv, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Sin movimiento"
      etiquetaTabla="Sin movimiento"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar esta información"
      [revision]="revision()"
      [habilitada]="diasAplicados() !== null"
      mensajeSinFiltro="Los días sin movimiento los define el negocio: escribe cuántos y pulsa «Consultar». No hay un valor por omisión."
      tituloVacio="Ningún producto con existencia lleva tantos días sin movimiento"
      elementos="productos"
    >
      <form
        filtros
        class="herramientas"
        novalidate
        (submit)="consultar($event)"
        aria-label="Filtros de sin movimiento"
      >
        <ui-campo etiqueta="Días sin movimiento" [(valor)]="dias" [error]="errorDias()" />
        <app-selector-almacen
          etiqueta="Almacén"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="almacen"
        />
        <button uiBoton type="submit" variante="primario" data-consultar>Consultar</button>
      </form>
    </app-lista-inv>
    <ng-template #celdaProducto let-r>{{ r.codigo }} · {{ r.nombre }}</ng-template>
    <ng-template #celdaAlmacen let-r>{{ almacenes.nombre(r.almacenId) }}</ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SinMovimiento {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.costo),
  );

  /** Sin valor por omisión: lo decide el negocio. */
  protected readonly dias = signal('');
  protected readonly almacen = signal<string | null>('');
  protected readonly errorDias = signal<string | null>(null);
  protected readonly diasAplicados = signal<number | null>(null);
  private readonly almacenAplicado = signal('');
  protected readonly revision = computed(() => `${this.diasAplicados()}|${this.almacenAplicado()}`);

  private readonly celdaProducto =
    viewChild<TemplateRef<{ $implicit: RenglonSinMovimiento }>>('celdaProducto');
  private readonly celdaAlmacen =
    viewChild<TemplateRef<{ $implicit: RenglonSinMovimiento }>>('celdaAlmacen');
  protected readonly columnas = computed<ColumnaTabla<RenglonSinMovimiento>[]>(() => [
    { clave: 'producto', encabezado: 'Producto', peso: 3, plantilla: this.celdaProducto() },
    { clave: 'almacen', encabezado: 'Almacén', peso: 2, plantilla: this.celdaAlmacen() },
    {
      clave: 'existencia',
      encabezado: 'Existencia',
      tipo: 'cifra',
      valor: (r) => cantidad(r.existencia),
    },
    {
      clave: 'ultimo',
      encabezado: 'Último movimiento',
      valor: (r) => (r.ultimoMovimientoEn ? mostrarFecha(r.ultimoMovimientoEn) : 'Sin movimientos'),
    },
    {
      clave: 'dias',
      encabezado: 'Días sin movimiento',
      tipo: 'cifra',
      valor: (r) => r.diasSinMovimiento,
    },
    // El costo y el valor no existen como columnas sin el permiso.
    ...(this.puedeCosto()
      ? [
          {
            clave: 'costoPromedio',
            encabezado: 'Costo promedio',
            minimo: 3,
            tipo: 'cifra' as const,
            valor: (r: RenglonSinMovimiento) => costoUnitario(r.costoPromedio),
          },
          {
            clave: 'valor',
            encabezado: 'Valor',
            tipo: 'cifra' as const,
            valor: (r: RenglonSinMovimiento) => importe(r.valor),
          },
        ]
      : []),
  ]);
  protected readonly claveFila = (r: RenglonSinMovimiento) => `${r.conceptoId}|${r.almacenId}`;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarSinMovimiento({
      ...p,
      dias: this.diasAplicados() as number,
      almacenId: this.almacenAplicado() || null,
    });

  protected consultar(evento: Event): void {
    evento.preventDefault();
    const t = this.dias().trim();
    const n = /^\d+$/.test(t) ? Number(t) : NaN;
    if (!(n > 0)) {
      this.errorDias.set('Escribe un número de días mayor que cero.');
      this.diasAplicados.set(null);
      return;
    }
    this.errorDias.set(null);
    this.almacenAplicado.set(this.almacen() ?? '');
    this.diasAplicados.set(n);
  }
}
