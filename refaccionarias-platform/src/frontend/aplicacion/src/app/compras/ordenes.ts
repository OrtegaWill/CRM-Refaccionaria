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
import { ColumnaTabla, OpcionSelector, Selector } from '@ui/pesados';
import { importe } from '../inventarios/comun-inv';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { ETIQUETA_DE_ORDEN, ETIQUETA_DE_RECEPCION, TONO_DE_ORDEN } from './orden-comun';
import { OrdenDetalle } from './orden-detalle';
import { OrdenFormulario } from './orden-formulario';
import { OrdenesServicio } from './orden.servicio';
import type { EstadoDeOrden, Orden } from './orden.servicio';
import { PERMISOS_COM } from './permisos';

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_ORDEN) as EstadoDeOrden[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_ORDEN[e],
  })),
];

/**
 * Órdenes de compra (IT-409; SPEC-COM-002 §5.3, FR-COM-008, US-COM-012 y 016): lista con filtro de estado y alta. Ver pide
 * `com.compra.registrar`; crear y confirmar piden además `cat.costo.consultar`. Sin ese permiso el servidor omite los importes
 * y la pantalla no los muestra.
 */
@Component({
  selector: 'app-ordenes',
  imports: [Boton, Insignia, ListaInv, Selector],
  template: `
    <app-lista-inv
      titulo="Órdenes de compra"
      etiquetaTabla="Órdenes de compra"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver órdenes de compra"
      [revision]="estado() ?? ''"
      tituloVacio="No hay órdenes con ese filtro"
      descripcionVacio="Una orden se crea en blanco, desde una requisición o desde una cotización; al enviarla nace su compra."
      elementos="órdenes"
      (activar)="ver($event)"
    >
      @if (puedeCrear()) {
        <button encabezado uiBoton type="button" variante="primario" data-nuevo (click)="nueva()">
          Crear orden
        </button>
      }
      <div filtros class="herramientas">
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
      </div>
    </app-lista-inv>
    <ng-template #celdaFolio let-o>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Ver orden ' + o.folio"
        (click)="ver(o)"
      >
        {{ o.folio }}
      </button>
    </ng-template>
    <ng-template #celdaEstado let-o>
      <ui-insignia [tono]="tono(o.estado)" [texto]="etiqueta(o.estado)" />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Ordenes {
  private readonly api = inject(OrdenesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.compra),
  );
  protected readonly verCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.costo),
  );
  protected readonly puedeCrear = computed(() => this.puedeVer() && this.verCosto());
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly estado = signal<string | null>('');
  protected etiqueta = (e: EstadoDeOrden) => ETIQUETA_DE_ORDEN[e];
  protected tono = (e: EstadoDeOrden) => TONO_DE_ORDEN[e];

  private readonly celdaFolio = viewChild<TemplateRef<{ $implicit: Orden }>>('celdaFolio');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Orden }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Orden>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', plantilla: this.celdaFolio() },
    { clave: 'proveedor', encabezado: 'Proveedor', peso: 2, valor: (o) => o.proveedor.nombre },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    {
      clave: 'recepcion',
      encabezado: 'Recepción',
      valor: (o) => (o.estadoRecepcion ? ETIQUETA_DE_RECEPCION[o.estadoRecepcion] : ''),
    },
    ...(this.verCosto()
      ? [
          {
            clave: 'importe',
            encabezado: 'Importe sin impuestos',
            tipo: 'cifra' as const,
            valor: (o: Orden) => (o.importeTotal === undefined ? '' : importe(o.importeTotal)),
          },
        ]
      : []),
    { clave: 'creadoEn', encabezado: 'Creada', valor: (o) => mostrarFecha(o.creadoEn) },
  ]);
  protected readonly claveFila = (o: Orden) => o.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listar({ ...p, estado: this.estado() || null });

  protected nueva(): void {
    if (!this.puedeCrear()) return;
    // La lista se relee al cerrar (también con la respuesta tardía): `releer` lo hace sin repetirlo aquí.
    this.superposicion.abrirPanel<Orden | false>(OrdenFormulario, {
      titulo: 'Crear orden de compra',
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }

  protected ver(o: Orden): void {
    this.superposicion.abrirPanel<boolean, { id: string }>(OrdenDetalle, {
      titulo: `Orden ${o.folio}`,
      datos: { id: o.id },
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }
}
