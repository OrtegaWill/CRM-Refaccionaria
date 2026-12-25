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
import type { EstadoDeTraspaso, Traspaso } from '@nucleo/inventarios';
import { Boton, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla, OpcionSelector, Selector } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';
import { AlmacenesDeInv } from './almacenes.servicio';
import { persona } from './comun-inv';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';
import { ETIQUETA_DE_TRASPASO, TONO_DE_TRASPASO, TraspasoDetalle } from './traspaso-detalle';
import { TraspasoFormulario } from './traspaso-formulario';

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_TRASPASO) as EstadoDeTraspaso[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_TRASPASO[e],
  })),
];

/**
 * Traspasos entre almacenes de la sucursal (IT-030; SPEC-INV-002 §5.1, FR-INV-013; BR-INV-007). Solicitar, autorizar y
 * recibir tienen su propio permiso. Lo que está en tránsito no cuenta como disponible del destino hasta recibirse. Los
 * traspasos entre sucursales no existen en E1.
 */
@Component({
  selector: 'app-traspasos',
  imports: [Boton, Insignia, ListaInv, Selector, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Traspasos"
      etiquetaTabla="Traspasos"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver traspasos"
      [revision]="revision()"
      tituloVacio="No hay traspasos con ese filtro"
      descripcionVacio="Un traspaso mueve mercancía entre dos almacenes de la sucursal, con su envío y su recepción."
      elementos="traspasos"
      (activar)="ver($event)"
    >
      @if (puedeSolicitar()) {
        <button
          encabezado
          uiBoton
          type="button"
          variante="primario"
          data-nuevo
          (click)="solicitar()"
        >
          Solicitar traspaso
        </button>
      }
      <div filtros class="herramientas">
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
        <app-selector-almacen
          etiqueta="Origen"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="origen"
        />
        <app-selector-almacen
          etiqueta="Destino"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="destino"
        />
      </div>
    </app-lista-inv>
    <ng-template #celdaFolio let-t>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Ver traspaso ' + t.folio"
        (click)="ver(t)"
      >
        {{ t.folio }}
      </button>
    </ng-template>
    <ng-template #celdaRuta let-t>
      {{ almacenes.nombre(t.almacenOrigenId) }} → {{ almacenes.nombre(t.almacenDestinoId) }}
    </ng-template>
    <ng-template #celdaEstado let-t>
      <ui-insignia [tono]="tono(t.estado)" [texto]="etiqueta(t.estado)" />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Traspasos {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeSolicitar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.solicitarTraspaso),
  );
  protected readonly puedeVer = computed(
    () =>
      this.puedeSolicitar() ||
      tienePermiso(this.sesion.permisos(), PERMISOS_INV.autorizarTraspaso) ||
      tienePermiso(this.sesion.permisos(), PERMISOS_INV.recibirTraspaso),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly estado = signal<string | null>('');
  protected readonly origen = signal<string | null>('');
  protected readonly destino = signal<string | null>('');
  protected readonly revision = computed(
    () => `${this.estado() ?? ''}|${this.origen() ?? ''}|${this.destino() ?? ''}`,
  );
  protected etiqueta = (e: EstadoDeTraspaso) => ETIQUETA_DE_TRASPASO[e];
  protected tono = (e: EstadoDeTraspaso) => TONO_DE_TRASPASO[e];

  private readonly celdaFolio = viewChild<TemplateRef<{ $implicit: Traspaso }>>('celdaFolio');
  private readonly celdaRuta = viewChild<TemplateRef<{ $implicit: Traspaso }>>('celdaRuta');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Traspaso }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Traspaso>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', plantilla: this.celdaFolio() },
    { clave: 'ruta', encabezado: 'Origen → destino', peso: 4, plantilla: this.celdaRuta() },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'lineas', encabezado: 'Productos', tipo: 'cifra', valor: (t) => t.lineas.length },
    { clave: 'solicito', encabezado: 'Solicitó', valor: (t) => persona(t.solicitadoPor) },
    {
      clave: 'enviadoEn',
      encabezado: 'Enviado el',
      valor: (t) => (t.enviadoEn ? mostrarFecha(t.enviadoEn) : ''),
    },
  ]);
  protected readonly claveFila = (t: Traspaso) => t.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarTraspasos({
      ...p,
      estado: (this.estado() as EstadoDeTraspaso) || null,
      almacenOrigenId: this.origen() || null,
      almacenDestinoId: this.destino() || null,
      destino: 'almacen',
    });

  protected async solicitar(): Promise<void> {
    if (!this.puedeSolicitar()) return;
    const ref = this.superposicion.abrirPanel<Traspaso | false>(TraspasoFormulario, {
      titulo: 'Solicitar traspaso',
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
    // Se relee siempre: aunque se cierre sin respuesta o tras «ya registrado», pudo quedar una solicitud nueva (IT-174).
    this.lista()?.recargar();
  }

  protected async ver(t: Traspaso): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, { id: string }>(TraspasoDetalle, {
      titulo: `Traspaso ${t.folio}`,
      datos: { id: t.id },
      ancho: 'amplio',
    });
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }
}
