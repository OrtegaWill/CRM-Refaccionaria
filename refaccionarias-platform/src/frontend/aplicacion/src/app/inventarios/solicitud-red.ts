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
import type {
  DireccionDeSolicitudRed,
  EstadoDeSolicitudRed,
  SolicitudRed,
} from '@nucleo/inventarios';
import { Boton, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla, OpcionSelector, Selector } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { SolicitudRedDetalle } from './solicitud-red-detalle';
import { ETIQUETA_DE_SOLICITUD_RED, TONO_DE_SOLICITUD_RED } from './solicitud-red-etiquetas';
import { SolicitudRedFormulario } from './solicitud-red-formulario';
import { SucursalesDeRed } from './solicitud-red-sucursales';

const DIRECCIONES: OpcionSelector[] = [
  { valor: 'enviadas', etiqueta: 'Enviadas (las que pedimos)' },
  { valor: 'recibidas', etiqueta: 'Recibidas (nos las pidieron)' },
];
const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_SOLICITUD_RED) as EstadoDeSolicitudRed[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_SOLICITUD_RED[e],
  })),
];

/**
 * Solicitudes entre sucursales (SPEC-INV-003 §5.1, US-INV-020; IT-455). «Enviadas» son las que esta sucursal pidió a otra;
 * «recibidas», las que otra le pidió (copia de solo lectura). Una solicitud no mueve existencias. Crear y cancelar piden
 * `inv.traspaso.solicitar`; rechazar, `inv.traspaso.autorizar`; leer, cualquiera de los tres permisos de traspaso.
 */
@Component({
  selector: 'app-solicitudes-red',
  imports: [Boton, Insignia, ListaInv, Selector],
  template: `
    <app-lista-inv
      titulo="Solicitudes a otras sucursales"
      etiquetaTabla="Solicitudes en red"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tiene permiso para ver solicitudes entre sucursales"
      [revision]="revision()"
      tituloVacio="No hay solicitudes con ese filtro"
      descripcionVacio="Una solicitud pide mercancía a otra sucursal de la empresa; no mueve existencias hasta que el traspaso se envía."
      elementos="solicitudes"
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
          Nueva solicitud
        </button>
      }
      <div filtros class="herramientas">
        <ui-selector etiqueta="Tipo" [opciones]="direcciones" [(valor)]="direccion" />
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
      </div>
    </app-lista-inv>
    <ng-template #celdaFolio let-s>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Ver solicitud ' + s.folio"
        (click)="ver(s)"
      >
        {{ s.folio }}
      </button>
    </ng-template>
    <ng-template #celdaEstado let-s>
      <ui-insignia [tono]="tono(s.estado)" [texto]="etiqueta(s.estado)" />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SolicitudesRed {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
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
  protected readonly direcciones = DIRECCIONES;
  protected readonly estados = ESTADOS;
  protected readonly direccion = signal<string | null>('enviadas');
  protected readonly estado = signal<string | null>('');
  protected readonly revision = computed(() => `${this.direccion() ?? ''}|${this.estado() ?? ''}`);
  protected etiqueta = (e: EstadoDeSolicitudRed) => ETIQUETA_DE_SOLICITUD_RED[e];
  protected tono = (e: EstadoDeSolicitudRed) => TONO_DE_SOLICITUD_RED[e];

  private readonly celdaFolio = viewChild<TemplateRef<{ $implicit: SolicitudRed }>>('celdaFolio');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: SolicitudRed }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<SolicitudRed>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', plantilla: this.celdaFolio() },
    {
      clave: 'sucursal',
      encabezado: this.direccion() === 'recibidas' ? 'Pide la sucursal' : 'Se pide a la sucursal',
      peso: 3,
      valor: (s) =>
        this.sucursales.nombre(
          s.direccion === 'recibidas' ? s.sucursalDestinoId : s.sucursalOrigenId,
        ),
    },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'lineas', encabezado: 'Productos', tipo: 'cifra', valor: (s) => s.lineas.length },
    {
      clave: 'solicitadaEn',
      encabezado: 'Solicitada el',
      valor: (s) => mostrarFecha(s.solicitadaEn),
    },
  ]);
  protected readonly claveFila = (s: SolicitudRed) => s.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarSolicitudesRed({
      ...p,
      direccion: (this.direccion() as DireccionDeSolicitudRed) || 'enviadas',
      estado: (this.estado() as EstadoDeSolicitudRed) || null,
    });

  constructor() {
    void this.sucursales.asegurar();
  }

  protected async solicitar(): Promise<void> {
    if (!this.puedeSolicitar()) return;
    const ref = this.superposicion.abrirPanel<SolicitudRed | false>(SolicitudRedFormulario, {
      titulo: 'Nueva solicitud a otra sucursal',
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
    // Se relee siempre: aunque se cierre sin respuesta, pudo quedar registrada.
    this.lista()?.recargar();
  }

  protected async ver(s: SolicitudRed): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, { solicitud: SolicitudRed }>(
      SolicitudRedDetalle,
      { titulo: `Solicitud ${s.folio}`, datos: { solicitud: s }, ancho: 'amplio' },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }
}
