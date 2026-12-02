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
import type { SugerenciaDeResurtido } from '@nucleo/inventarios';
import { ColumnaTabla } from '@ui/pesados';
import { AlmacenesDeInv } from './almacenes.servicio';
import { cantidad } from './comun-inv';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

const sinDefinir = (n: number | null) => (n === null ? 'Sin definir' : cantidad(n));

/**
 * Resurtido (IT-030; SPEC-INV-002 §5.1, FR-INV-015): los productos con disponible menor o igual a su punto de reorden y
 * la cantidad sugerida = máximo − disponible − en tránsito, nunca menor que cero. Sin máximo no hay sugerencia y se dice.
 * Es solo una lista: INV no consulta a compras, así que no descuenta lo pendiente de recibir; eso lo hace COM, que toma
 * esta misma lista. Desde aquí no se compra nada.
 */
@Component({
  selector: 'app-resurtido',
  imports: [ListaInv, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Resurtido"
      etiquetaTabla="Resurtido"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar el resurtido"
      [revision]="almacen() ?? ''"
      tituloVacio="Ningún producto necesita resurtido"
      descripcionVacio="Aparecen los productos con disponible menor o igual a su punto de reorden; define los puntos en Mínimos y máximos."
      elementos="productos"
    >
      <div filtros class="herramientas">
        <app-selector-almacen
          etiqueta="Almacén"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="almacen"
        />
      </div>
      <p class="ayuda" data-nota>
        La sugerencia no descuenta lo pendiente de recibir: Compras lo toma de esta lista y lo
        descuenta.
      </p>
    </app-lista-inv>
    <ng-template #celdaProducto let-r>{{ r.codigo }} · {{ r.nombre }}</ng-template>
    <ng-template #celdaAlmacen let-r>{{ almacenes.nombre(r.almacenId) }}</ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Resurtido {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly almacen = signal<string | null>('');

  private readonly celdaProducto =
    viewChild<TemplateRef<{ $implicit: SugerenciaDeResurtido }>>('celdaProducto');
  private readonly celdaAlmacen =
    viewChild<TemplateRef<{ $implicit: SugerenciaDeResurtido }>>('celdaAlmacen');
  protected readonly columnas = computed<ColumnaTabla<SugerenciaDeResurtido>[]>(() => [
    { clave: 'producto', encabezado: 'Producto', peso: 3, plantilla: this.celdaProducto() },
    { clave: 'almacen', encabezado: 'Almacén', peso: 2, plantilla: this.celdaAlmacen() },
    {
      clave: 'existencia',
      encabezado: 'Existencia',
      tipo: 'cifra',
      valor: (r) => cantidad(r.existencia),
    },
    {
      clave: 'disponible',
      encabezado: 'Disponible',
      tipo: 'cifra',
      valor: (r) => cantidad(r.disponible),
    },
    {
      clave: 'enTransito',
      encabezado: 'En tránsito',
      tipo: 'cifra',
      valor: (r) => cantidad(r.enTransito),
    },
    { clave: 'minimo', encabezado: 'Mínimo', tipo: 'cifra', valor: (r) => sinDefinir(r.minimo) },
    {
      clave: 'reorden',
      encabezado: 'Punto de reorden',
      tipo: 'cifra',
      valor: (r) => cantidad(r.puntoReorden),
    },
    { clave: 'maximo', encabezado: 'Máximo', tipo: 'cifra', valor: (r) => sinDefinir(r.maximo) },
    {
      clave: 'sugerida',
      encabezado: 'Cantidad sugerida',
      tipo: 'cifra',
      valor: (r) =>
        r.cantidadSugerida === null || r.sinMaximo
          ? 'Sin máximo definido'
          : cantidad(r.cantidadSugerida),
    },
  ]);
  protected readonly claveFila = (r: SugerenciaDeResurtido) => `${r.conceptoId}|${r.almacenId}`;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarResurtido({ ...p, almacenId: this.almacen() || null });
}
