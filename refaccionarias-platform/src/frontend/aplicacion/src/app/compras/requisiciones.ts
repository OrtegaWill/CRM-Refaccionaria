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
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { ETIQUETA_DE_REQUISICION, TONO_DE_REQUISICION } from './requisicion-comun';
import { PERMISOS_COM } from './permisos';
import { RequisicionDetalle } from './requisicion-detalle';
import { RequisicionFormulario } from './requisicion-formulario';
import { RequisicionesServicio } from './requisicion.servicio';
import type { EstadoDeRequisicion, Requisicion } from './requisicion.servicio';

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_REQUISICION) as EstadoDeRequisicion[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_REQUISICION[e],
  })),
];

/**
 * Requisiciones (IT-402; SPEC-COM-002 §5.1, FR-COM-006, US-COM-010): lista con filtro de estado y alta. Quien tiene
 * `com.requisicion.registrar` las pide; quien tiene `com.compra.registrar` las ve y puede rechazarlas. Ninguna respuesta trae
 * costos y la pantalla no los pide.
 */
@Component({
  selector: 'app-requisiciones',
  imports: [Boton, Insignia, ListaInv, Selector],
  template: `
    <app-lista-inv
      titulo="Requisiciones"
      etiquetaTabla="Requisiciones"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver requisiciones"
      [revision]="estado() ?? ''"
      tituloVacio="No hay requisiciones con ese filtro"
      descripcionVacio="Una requisición pide mercancía al comprador; el comprador la atiende con sus órdenes."
      elementos="requisiciones"
      (activar)="ver($event)"
    >
      @if (puedeRegistrar()) {
        <button encabezado uiBoton type="button" variante="primario" data-nuevo (click)="nueva()">
          Registrar requisición
        </button>
      }
      <div filtros class="herramientas">
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
      </div>
    </app-lista-inv>
    <ng-template #celdaFolio let-r>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Ver requisición ' + r.folio"
        (click)="ver(r)"
      >
        {{ r.folio }}
      </button>
    </ng-template>
    <ng-template #celdaEstado let-r>
      <ui-insignia [tono]="tono(r.estado)" [texto]="etiqueta(r.estado)" />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Requisiciones {
  private readonly api = inject(RequisicionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeRegistrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.requisicion),
  );
  protected readonly puedeVer = computed(
    () => this.puedeRegistrar() || tienePermiso(this.sesion.permisos(), PERMISOS_COM.compra),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly estado = signal<string | null>('');
  protected etiqueta = (e: EstadoDeRequisicion) => ETIQUETA_DE_REQUISICION[e];
  protected tono = (e: EstadoDeRequisicion) => TONO_DE_REQUISICION[e];

  private readonly celdaFolio = viewChild<TemplateRef<{ $implicit: Requisicion }>>('celdaFolio');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Requisicion }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Requisicion>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', plantilla: this.celdaFolio() },
    { clave: 'area', encabezado: 'Área', peso: 2, valor: (r) => r.area ?? '' },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    {
      clave: 'solicitante',
      encabezado: 'Solicitante',
      peso: 2,
      valor: (r) => r.solicitante.nombre,
    },
    { clave: 'creadoEn', encabezado: 'Registrada', valor: (r) => mostrarFecha(r.creadoEn) },
  ]);
  protected readonly claveFila = (r: Requisicion) => r.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listar({ ...p, estado: this.estado() || null });

  protected nueva(): void {
    if (!this.puedeRegistrar()) return;
    // La lista se relee al cerrar (también con la respuesta tardía): `releer` lo hace sin repetirlo aquí.
    this.superposicion.abrirPanel<Requisicion | false>(RequisicionFormulario, {
      titulo: 'Registrar requisición',
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }

  protected ver(r: Requisicion): void {
    this.superposicion.abrirPanel<boolean, { id: string }>(RequisicionDetalle, {
      titulo: `Requisición ${r.folio}`,
      datos: { id: r.id },
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
  }
}
