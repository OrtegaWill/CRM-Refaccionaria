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
import { InventariosServicio } from '@nucleo/inventarios';
import type { ProductoAlmacen } from '@nucleo/inventarios';
import { Boton, SuperposicionServicio } from '@ui';
import { Busqueda, ColumnaTabla } from '@ui/pesados';
import { AlmacenesDeInv } from './almacenes.servicio';
import { cantidad, concepto } from './comun-inv';
import { ListaInv } from './lista-inv';
import { MinimoFormulario } from './minimo-formulario';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

const valor = (n: number | null) => (n === null ? 'Sin definir' : cantidad(n));

/**
 * Mínimos, puntos de reorden y máximos (IT-030; SPEC-INV-002 §5.1, FR-INV-015). Leer y escribir piden
 * `inv.movimiento.registrar`. Los umbrales reales son del negocio: lo que no está definido se dice «Sin definir» y nada se
 * siembra. Cambiar un umbral no toca ninguna existencia; queda en bitácora.
 */
@Component({
  selector: 'app-minimos',
  imports: [Boton, Busqueda, ListaInv, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Mínimos y máximos"
      etiquetaTabla="Mínimos y máximos"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar mínimos y máximos"
      [revision]="revision()"
      tituloVacio="Todavía no hay mínimos ni máximos definidos"
      descripcionVacio="Los umbrales son del negocio: define el primero cuando los tengas."
      elementos="productos"
      (activar)="abrir($event)"
    >
      <button encabezado uiBoton type="button" variante="primario" data-nuevo (click)="abrir(null)">
        Definir umbrales
      </button>
      <div filtros class="herramientas">
        <ui-busqueda
          etiqueta="Buscar producto"
          marcador="Código o nombre"
          [(valor)]="texto"
          (buscar)="buscar()"
          (accion)="buscar()"
        />
        <app-selector-almacen
          etiqueta="Almacén"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="almacen"
        />
      </div>
    </app-lista-inv>
    <ng-template #celdaProducto let-p>{{ nombre(p) }}</ng-template>
    <ng-template #celdaAlmacen let-p>{{ almacenes.nombre(p.almacenId) }}</ng-template>
    <ng-template #celdaAcciones let-p>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Editar umbrales de ' + nombre(p)"
        (click)="abrir(p)"
      >
        Editar
      </button>
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Minimos {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.registrar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly texto = signal('');
  private readonly q = signal('');
  protected readonly almacen = signal<string | null>('');
  protected readonly revision = computed(() => `${this.q()}|${this.almacen() ?? ''}`);
  protected nombre = concepto;

  private readonly celdaProducto =
    viewChild<TemplateRef<{ $implicit: ProductoAlmacen }>>('celdaProducto');
  private readonly celdaAlmacen =
    viewChild<TemplateRef<{ $implicit: ProductoAlmacen }>>('celdaAlmacen');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: ProductoAlmacen }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<ProductoAlmacen>[]>(() => [
    { clave: 'producto', encabezado: 'Producto', peso: 3, plantilla: this.celdaProducto() },
    { clave: 'almacen', encabezado: 'Almacén', peso: 2, plantilla: this.celdaAlmacen() },
    { clave: 'minimo', encabezado: 'Mínimo', tipo: 'cifra', valor: (p) => valor(p.minimo) },
    {
      clave: 'reorden',
      encabezado: 'Punto de reorden',
      tipo: 'cifra',
      valor: (p) => valor(p.puntoReorden),
    },
    { clave: 'maximo', encabezado: 'Máximo', tipo: 'cifra', valor: (p) => valor(p.maximo) },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (p: ProductoAlmacen) => `${p.conceptoId}|${p.almacenId}`;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarProductosAlmacen({
      ...p,
      q: this.q() || undefined,
      almacenId: this.almacen() || null,
    });

  protected buscar(): void {
    this.q.set(this.texto().trim());
  }

  protected async abrir(registro: ProductoAlmacen | null): Promise<void> {
    const ref = this.superposicion.abrirPanel<
      boolean,
      { registro: ProductoAlmacen | null; almacenTexto?: string }
    >(MinimoFormulario, {
      titulo: registro ? 'Editar umbrales' : 'Definir umbrales',
      datos: {
        registro,
        almacenTexto: registro ? this.almacenes.nombre(registro.almacenId) : undefined,
      },
    });
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }
}
