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
import type { EstadoDeEntrante, TraspasoEntrante } from '@nucleo/inventarios';
import { Boton, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla, OpcionSelector, Selector } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { RecepcionRedDetalle } from './recepcion-red-detalle';
import { ETIQUETA_DE_ENTRANTE, TONO_DE_ENTRANTE } from './recepcion-red-etiquetas';
import { SucursalesDeRed } from './solicitud-red-sucursales';

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_ENTRANTE) as EstadoDeEntrante[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_ENTRANTE[e],
  })),
];

/**
 * Traspasos por recibir (SPEC-INV-003 §5.1, AC-INV-12, US-INV-020; IT-465): lo que otras sucursales enviaron y esta ya
 * conoce. Ver y recibir piden `inv.traspaso.recibir`. La lista no trae costos; el detalle los muestra solo con
 * `cat.costo.consultar`.
 */
@Component({
  selector: 'app-recepcion-red',
  imports: [Insignia, ListaInv, Selector, Boton],
  template: `
    <app-lista-inv
      titulo="Traspasos por recibir"
      etiquetaTabla="Traspasos por recibir"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para recibir traspasos"
      [revision]="revision()"
      tituloVacio="No hay traspasos por recibir con ese filtro"
      descripcionVacio="Aquí aparecen los envíos que otras sucursales te mandan, en cuanto llegan a esta sucursal."
      elementos="traspasos"
      (activar)="ver($event)"
    >
      <div filtros class="herramientas">
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
      </div>
    </app-lista-inv>
    <ng-template #celdaFolio let-t>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Recibir traspaso ' + t.folio"
        (click)="ver(t)"
      >
        {{ t.folio }}
      </button>
    </ng-template>
    <ng-template #celdaEstado let-t>
      <ui-insignia [tono]="tono(t.estado)" [texto]="etiqueta(t.estado)" />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RecepcionRed {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sucursales = inject(SucursalesDeRed);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.recibirTraspaso),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly estado = signal<string | null>('');
  protected readonly revision = computed(() => this.estado() ?? '');
  protected etiqueta = (e: EstadoDeEntrante) => ETIQUETA_DE_ENTRANTE[e];
  protected tono = (e: EstadoDeEntrante) => TONO_DE_ENTRANTE[e];

  private readonly celdaFolio =
    viewChild<TemplateRef<{ $implicit: TraspasoEntrante }>>('celdaFolio');
  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: TraspasoEntrante }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<TraspasoEntrante>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', plantilla: this.celdaFolio() },
    {
      clave: 'origen',
      encabezado: 'Sucursal de origen',
      peso: 3,
      valor: (t) => this.sucursales.nombre(t.sucursalOrigenId),
    },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'lineas', encabezado: 'Productos', tipo: 'cifra', valor: (t) => t.lineas.length },
    { clave: 'enviadoEn', encabezado: 'Enviado el', valor: (t) => mostrarFecha(t.enviadoEn) },
  ]);
  protected readonly claveFila = (t: TraspasoEntrante) => t.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarTraspasosEntrantes({
      ...p,
      estado: (this.estado() as EstadoDeEntrante) || null,
    });

  constructor() {
    void this.sucursales.asegurar();
  }

  protected async ver(t: TraspasoEntrante): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, { id: string }>(RecepcionRedDetalle, {
      titulo: `Recibir traspaso ${t.folio}`,
      datos: { id: t.id },
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }
}
