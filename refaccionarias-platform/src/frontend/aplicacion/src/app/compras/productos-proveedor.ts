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
import type { ProductoProveedor } from '@nucleo/compras';
import { Boton, Campo, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla, OpcionSelector, Selector } from '@ui/pesados';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { costoUnitario } from '../inventarios/comun-inv';
import { ListaInv } from '../inventarios/lista-inv';
import { PERMISOS_COM } from './permisos';
import { ProductoProveedorFormulario } from './productos-proveedor-formulario';
import { SelectorTercero } from './selector-tercero';

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  { valor: 'true', etiqueta: 'Activos' },
  { valor: 'false', etiqueta: 'Inactivos' },
];

/**
 * Productos por proveedor (IT-116; SPEC-COM-001 §5.1, FR-COM-001). Son de la empresa. Todo pide `com.compra.registrar`; el
 * último costo, además, `cat.costo.consultar`. No se borran: se desactivan. Elegir proveedor o producto pide el permiso de
 * consultarlos: sin él, ese filtro no aparece y no se ofrece el alta.
 */
@Component({
  selector: 'app-productos-proveedor',
  imports: [Boton, Campo, Insignia, ListaInv, Selector, SelectorConcepto, SelectorTercero],
  template: `
    <app-lista-inv
      titulo="Productos por proveedor"
      etiquetaTabla="Productos por proveedor"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver los productos por proveedor"
      [revision]="revision()"
      tituloVacio="No hay productos por proveedor con ese filtro"
      descripcionVacio="Relaciona un producto del catálogo con el proveedor que lo surte."
      varianteVacio="sin-resultados"
      elementos="productos"
      (activar)="abrir($event)"
    >
      @if (puedeCrear()) {
        <button
          encabezado
          uiBoton
          type="button"
          variante="primario"
          data-nuevo
          (click)="abrir(null)"
        >
          Agregar producto
        </button>
      }
      <div filtros class="herramientas">
        @if (puedeElegirProveedor()) {
          <app-selector-tercero
            etiqueta="Proveedor"
            rol="proveedor"
            combo
            todos="Todos los proveedores"
            [(valor)]="proveedorId"
          />
        }
        @if (puedeElegirConcepto()) {
          <app-selector-concepto
            etiqueta="Producto"
            todos="Todos los productos"
            [(valor)]="conceptoId"
          />
        }
        <ui-campo etiqueta="Buscar por código o nombre" [(valor)]="texto" />
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
      </div>
    </app-lista-inv>
    <ng-template #celdaEstado let-p>
      <ui-insignia
        [tono]="p.activo ? 'correcto' : 'neutra'"
        [texto]="p.activo ? 'Activo' : 'Inactivo'"
      />
    </ng-template>
    <ng-template #celdaAcciones let-p>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Editar ' + p.nombre + ' de ' + p.proveedor.nombre"
        (click)="abrir(p)"
      >
        Editar
      </button>
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductosProveedor {
  private readonly api = inject(ComprasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);

  private readonly tiene = (permiso: string) => tienePermiso(this.sesion.permisos(), permiso);
  protected readonly puedeVer = computed(() => this.tiene(PERMISOS_COM.compra));
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeElegirProveedor = computed(() =>
    this.tiene(PERMISOS_COM.consultarTerceros),
  );
  protected readonly puedeElegirConcepto = computed(() =>
    this.tiene(PERMISOS_COM.consultarConceptos),
  );
  protected readonly puedeCrear = computed(
    () => this.puedeVer() && this.puedeElegirProveedor() && this.puedeElegirConcepto(),
  );

  protected readonly estados = ESTADOS;
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly conceptoId = signal<string | null>(null);
  protected readonly texto = signal('');
  protected readonly estado = signal<string | null>('');
  protected readonly revision = computed(
    () =>
      `${this.proveedorId() ?? ''}|${this.conceptoId() ?? ''}|${this.texto().trim()}|${this.estado() ?? ''}`,
  );

  private readonly lista = viewChild(ListaInv);
  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: ProductoProveedor }>>('celdaEstado');
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: ProductoProveedor }>>('celdaAcciones');

  protected readonly columnas = computed<ColumnaTabla<ProductoProveedor>[]>(() => [
    { clave: 'proveedor', encabezado: 'Proveedor', peso: 2, valor: (p) => p.proveedor.nombre },
    {
      clave: 'producto',
      encabezado: 'Producto',
      peso: 3,
      valor: (p) => `${p.codigo} · ${p.nombre}`,
    },
    {
      clave: 'codigoProveedor',
      encabezado: 'Código del proveedor',
      valor: (p) => p.codigoProveedor ?? '',
    },
    { clave: 'principal', encabezado: 'Principal', valor: (p) => (p.esPrincipal ? 'Sí' : '') },
    ...(this.tiene(PERMISOS_COM.costo)
      ? [
          {
            clave: 'ultimoCosto',
            encabezado: 'Último costo',
            tipo: 'cifra' as const,
            valor: (p: ProductoProveedor) =>
              p.ultimoCosto === undefined ? '' : costoUnitario(p.ultimoCosto),
          },
        ]
      : []),
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (p: ProductoProveedor) => p.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarProductosProveedor({
      ...p,
      proveedorId: this.proveedorId() || null,
      conceptoId: this.conceptoId() || null,
      q: this.texto().trim() || null,
      activo: this.estado() ? this.estado() === 'true' : null,
    });

  protected async abrir(producto: ProductoProveedor | null): Promise<void> {
    if (producto ? !this.puedeVer() : !this.puedeCrear()) return;
    const ref = this.superposicion.abrirPanel<void, { producto: ProductoProveedor | null }>(
      ProductoProveedorFormulario,
      {
        titulo: producto ? 'Editar producto del proveedor' : 'Agregar producto del proveedor',
        datos: { producto },
      },
    );
    await firstValueFrom(ref.cerrado, { defaultValue: undefined });
    // Se relee siempre: también al salir con Escape tras un envío cuya respuesta no llegó.
    this.lista()?.recargar();
  }
}
