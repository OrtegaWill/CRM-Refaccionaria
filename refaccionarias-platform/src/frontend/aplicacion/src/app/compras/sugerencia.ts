import { HttpClient } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  Injectable,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import type { Pagina } from '@nucleo/administracion/administracion.tipos';
import { llamarApi, parametros } from '@nucleo/comun/llamar-api';
import { MENSAJES_COM } from '@nucleo/compras';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { ColumnaTabla } from '@ui/pesados';
import { AlmacenesDeInv } from '../inventarios/almacenes.servicio';
import { cantidad } from '../inventarios/comun-inv';
import { ListaInv } from '../inventarios/lista-inv';
import { SelectorAlmacen } from '../inventarios/selector-almacen';
import { PERMISOS_COM } from './permisos';

/** Un renglón de `GET /com/sugerencia-compra` (SPEC-COM-001 §5.1, FR-COM-009). Las cantidades las calcula el servidor. */
export interface SugerenciaDeCompra {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly almacenId: string;
  readonly existencia: number;
  readonly disponible: number;
  readonly enTransito: number;
  readonly minimo: number | null;
  readonly maximo: number | null;
  readonly puntoReorden: number;
  readonly cantidadSugerida: number | null;
  readonly pendienteDeRecibir: number;
  readonly pendienteSinAlmacen: number;
  readonly cantidadAComprar: number | null;
  readonly sinMaximo: boolean;
}

/** La única petición de esta pantalla. Empresa y sucursal salen de la sesión. */
@Injectable({ providedIn: 'root' })
export class SugerenciaDeCompraServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  listar(c: { pagina: number; tamano: number; almacenId: string | null }) {
    return llamarApi(
      this.http.get<Pagina<SugerenciaDeCompra>>(`${this.entorno.urlApi}/com/sugerencia-compra`, {
        params: parametros(c, { almacenId: c.almacenId }),
      }),
      MENSAJES_COM,
    );
  }
}

const oSinMaximo = (n: number | null) => (n === null ? 'Sin máximo definido' : cantidad(n));

/**
 * Sugerencia de compra (IT-146; FR-COM-009, SPEC-INV-002 §6.4): la lista de resurtido de INV menos lo pendiente de recibir.
 * Es solo una lista: desde aquí no se crea ninguna compra. Lo pendiente de compras sin almacén, cuando no hay un único
 * almacén vendible, se muestra aparte y no se descuenta.
 */
@Component({
  selector: 'app-sugerencia-de-compra',
  imports: [ListaInv, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Sugerencia de compra"
      etiquetaTabla="Sugerencia de compra"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver la sugerencia de compra"
      [revision]="almacen() ?? ''"
      tituloVacio="Ningún producto necesita resurtido"
      descripcionVacio="Aparecen los productos con disponible menor o igual a su punto de reorden; define los puntos en Inventarios, Mínimos y máximos."
      elementos="productos"
    >
      @if (veAlmacenes()) {
        <div filtros class="herramientas">
          <app-selector-almacen
            etiqueta="Almacén"
            marcador="Todos los almacenes"
            [conTodos]="true"
            [(valor)]="almacen"
          />
        </div>
      }
      <p class="ayuda" data-nota>
        A comprar es lo sugerido menos lo pendiente de recibir, nunca menor que cero. Lo pendiente
        de compras sin almacén, cuando no hay un solo almacén vendible, se muestra aparte y no se
        descuenta.
      </p>
    </app-lista-inv>
    <ng-template #celdaProducto let-r>{{ r.codigo }} · {{ r.nombre }}</ng-template>
    <ng-template #celdaAlmacen let-r>{{
      veAlmacenes() ? almacenes.nombre(r.almacenId) : 'Sin permiso para ver el nombre'
    }}</ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SugerenciaDeCompraPantalla {
  private readonly api = inject(SugerenciaDeCompraServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.compra),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly veAlmacenes = computed(
    () => this.puedeVer() && tienePermiso(this.sesion.permisos(), PERMISOS_COM.consultarAlmacenes),
  );
  protected readonly almacen = signal<string | null>('');

  private readonly celdaProducto =
    viewChild<TemplateRef<{ $implicit: SugerenciaDeCompra }>>('celdaProducto');
  private readonly celdaAlmacen =
    viewChild<TemplateRef<{ $implicit: SugerenciaDeCompra }>>('celdaAlmacen');
  protected readonly columnas = computed<ColumnaTabla<SugerenciaDeCompra>[]>(() => [
    { clave: 'producto', encabezado: 'Producto', peso: 3, plantilla: this.celdaProducto() },
    { clave: 'almacen', encabezado: 'Almacén', peso: 2, plantilla: this.celdaAlmacen() },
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
    {
      clave: 'sugerida',
      encabezado: 'Sugerida',
      tipo: 'cifra',
      valor: (r) => oSinMaximo(r.cantidadSugerida),
    },
    {
      clave: 'pendiente',
      encabezado: 'Pendiente de recibir',
      tipo: 'cifra',
      valor: (r) => cantidad(r.pendienteDeRecibir),
    },
    {
      clave: 'sinAlmacen',
      encabezado: 'Pendiente sin almacén',
      tipo: 'cifra',
      valor: (r) => cantidad(r.pendienteSinAlmacen),
    },
    {
      clave: 'aComprar',
      encabezado: 'A comprar',
      tipo: 'cifra',
      valor: (r) => oSinMaximo(r.cantidadAComprar),
    },
  ]);
  protected readonly claveFila = (r: SugerenciaDeCompra) => `${r.conceptoId}|${r.almacenId}`;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listar({ ...p, almacenId: this.almacen() || null });
}
