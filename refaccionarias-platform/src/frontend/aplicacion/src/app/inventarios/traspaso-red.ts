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
import { SucursalesDeRed } from './solicitud-red-sucursales';
import { ETIQUETA_DE_TRASPASO, TONO_DE_TRASPASO, TraspasoDetalle } from './traspaso-detalle';
import { TraspasoRedDetalle } from './traspaso-red-detalle';
import { TraspasoRedFormulario } from './traspaso-red-formulario';

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_TRASPASO) as EstadoDeTraspaso[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_TRASPASO[e],
  })),
];

/**
 * Traspasos desde esta sucursal hacia otra (SPEC-INV-003 §5.1, US-INV-020; IT-456). La lista del servidor no tiene filtro
 * «solo a sucursal»: se muestran todos y el destino dice «Sucursal X» o el almacén; un traspaso entre almacenes abre su
 * detalle de siempre. Crear pide `inv.traspaso.solicitar`; recibir y cerrar no están aquí (PI2).
 */
@Component({
  selector: 'app-traspasos-red',
  imports: [Boton, Insignia, ListaInv, Selector],
  template: `
    <app-lista-inv
      titulo="Traspasos a sucursal"
      etiquetaTabla="Traspasos a sucursal"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver traspasos"
      [revision]="revision()"
      tituloVacio="No hay traspasos con ese filtro"
      descripcionVacio="Un traspaso a sucursal envía mercancía a otra sucursal de la empresa, con su autorización y su envío."
      elementos="traspasos"
      (activar)="ver($event)"
    >
      @if (puedeSolicitar()) {
        <button encabezado uiBoton type="button" variante="primario" data-nuevo (click)="crear()">
          Nuevo traspaso a sucursal
        </button>
      }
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
        [attr.aria-label]="'Ver traspaso ' + t.folio"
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
export class TraspasosRed {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly almacenes = inject(AlmacenesDeInv);
  private readonly sucursales = inject(SucursalesDeRed);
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
  protected readonly revision = computed(() => this.estado() ?? '');
  protected etiqueta = (e: EstadoDeTraspaso) => ETIQUETA_DE_TRASPASO[e];
  protected tono = (e: EstadoDeTraspaso) => TONO_DE_TRASPASO[e];

  private readonly celdaFolio = viewChild<TemplateRef<{ $implicit: Traspaso }>>('celdaFolio');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Traspaso }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Traspaso>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', plantilla: this.celdaFolio() },
    {
      clave: 'ruta',
      encabezado: 'Origen → destino',
      peso: 4,
      valor: (t) =>
        `${this.almacenes.nombre(t.almacenOrigenId)} → ${
          t.sucursalDestinoId
            ? `Sucursal ${this.sucursales.nombre(t.sucursalDestinoId)}`
            : this.almacenes.nombre(t.almacenDestinoId)
        }`,
    },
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
      destino: 'sucursal',
    });

  constructor() {
    void this.almacenes.asegurar();
    void this.sucursales.asegurar();
  }

  protected async crear(): Promise<void> {
    if (!this.puedeSolicitar()) return;
    const ref = this.superposicion.abrirPanel<Traspaso | false>(TraspasoRedFormulario, {
      titulo: 'Nuevo traspaso a sucursal',
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
    // Se relee siempre: aunque se cierre sin respuesta, pudo quedar registrado.
    this.lista()?.recargar();
  }

  protected async ver(t: Traspaso): Promise<void> {
    const componente = t.sucursalDestinoId ? TraspasoRedDetalle : TraspasoDetalle;
    const ref = this.superposicion.abrirPanel<boolean, { id: string }>(componente, {
      titulo: `Traspaso ${t.folio}`,
      datos: { id: t.id },
      ancho: 'amplio',
    });
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }
}
