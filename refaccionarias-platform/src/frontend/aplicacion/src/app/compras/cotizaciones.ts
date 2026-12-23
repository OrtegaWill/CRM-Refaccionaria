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
import { Boton, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla, Segmentado } from '@ui/pesados';
import { ListaInv } from '../inventarios/lista-inv';
import { plazo } from './cotizacion-comun';
import { CotizacionDetalle } from './cotizacion-detalle';
import { CotizacionFormulario } from './cotizacion-formulario';
import { CotizacionesServicio } from './cotizacion.servicio';
import type { Cotizacion } from './cotizacion.servicio';
import { PERMISOS_COM } from './permisos';

type Vista = 'todas' | 'vigentes';
const VISTAS = [
  { valor: 'todas' as Vista, etiqueta: 'Todas' },
  { valor: 'vigentes' as Vista, etiqueta: 'Solo vigentes' },
];

/**
 * Cotizaciones de proveedor (IT-402; SPEC-COM-002 §5.2, FR-COM-007, US-COM-011): lista, alta y descarte. Todo pide
 * `com.compra.registrar` y `cat.costo.consultar`: sin el segundo el servidor no deja ni leer ni capturar. No se edita ni se
 * borra: se descarta. La comparación está en su pantalla y solo marca; no elige proveedor ni crea órdenes.
 */
@Component({
  selector: 'app-cotizaciones',
  imports: [Boton, Insignia, ListaInv, Segmentado],
  template: `
    <app-lista-inv
      titulo="Cotizaciones de proveedor"
      etiquetaTabla="Cotizaciones de proveedor"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver cotizaciones de proveedor"
      [revision]="vista()"
      tituloVacio="No hay cotizaciones con ese filtro"
      descripcionVacio="Una cotización guarda lo que ofreció un proveedor; sirve para compararlas antes de comprar."
      elementos="cotizaciones"
      (activar)="ver($event)"
    >
      @if (puedeVer()) {
        <button encabezado uiBoton type="button" variante="primario" data-nuevo (click)="nueva()">
          Registrar cotización
        </button>
      }
      <div filtros class="herramientas">
        <ui-segmentado etiqueta="Vista" [opciones]="vistas" [(valor)]="vistaElegida" />
      </div>
    </app-lista-inv>
    <ng-template #celdaProveedor let-c>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        class="nombre-en-celda"
        [attr.aria-label]="'Ver cotización de ' + c.proveedor.nombre"
        [attr.title]="c.proveedor.nombre"
        (click)="ver(c)"
      >
        <span>{{ c.proveedor.nombre }}</span>
      </button>
    </ng-template>
    <ng-template #celdaEstado let-c>
      @if (c.descartada) {
        <ui-insignia tono="neutra" texto="Descartada" />
      } @else if (c.vencida) {
        <ui-insignia tono="advertencia" texto="Vencida" />
      } @else {
        <ui-insignia tono="correcto" texto="Vigente" />
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Cotizaciones {
  private readonly api = inject(CotizacionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_COM.compra) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_COM.costo),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly vistas = VISTAS;
  protected readonly vistaElegida = signal<Vista | null>('todas');
  protected readonly vista = computed<Vista>(() => this.vistaElegida() ?? 'todas');

  private readonly celdaProveedor =
    viewChild<TemplateRef<{ $implicit: Cotizacion }>>('celdaProveedor');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Cotizacion }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Cotizacion>[]>(() => [
    { clave: 'proveedor', encabezado: 'Proveedor', peso: 3, plantilla: this.celdaProveedor() },
    { clave: 'referencia', encabezado: 'Referencia', valor: (c) => c.referenciaProveedor ?? '' },
    { clave: 'fecha', encabezado: 'Fecha', valor: (c) => c.fecha },
    {
      clave: 'vigente',
      encabezado: 'Vigente hasta',
      valor: (c) => c.vigenteHasta ?? 'Sin vigencia',
    },
    { clave: 'plazo', encabezado: 'Plazo', valor: (c) => plazo(c.plazoEntregaDias) },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
  ]);
  protected readonly claveFila = (c: Cotizacion) => c.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listar({ ...p, vigentes: this.vista() === 'vigentes' });

  protected nueva(): void {
    this.superposicion.abrirPanel<Cotizacion | false>(CotizacionFormulario, {
      titulo: 'Registrar cotización',
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }

  protected ver(c: Cotizacion): void {
    this.superposicion.abrirPanel<boolean, { id: string }>(CotizacionDetalle, {
      titulo: `Cotización de ${c.proveedor.nombre}`,
      datos: { id: c.id },
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }
}
