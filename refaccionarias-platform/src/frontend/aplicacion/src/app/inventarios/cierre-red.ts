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
import { CierreRedDetalle } from './cierre-red-detalle';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { SucursalesDeRed } from './solicitud-red-sucursales';
import { ETIQUETA_DE_TRASPASO, TONO_DE_TRASPASO } from './traspaso-detalle';

/** Los estados en que un traspaso a sucursal tiene algo que hacer desde el origen: enviar parcial o cerrar. */
const ESTADOS_DE_SEGUIMIENTO: readonly EstadoDeTraspaso[] = [
  'autorizado',
  'enviado',
  'recibidoParcial',
  'recibido',
  'cerrado',
];
// Diseño 2026-12 (regla del dueño): todo combo de estado puede volver a «Todos».
const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...ESTADOS_DE_SEGUIMIENTO.map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_TRASPASO[e],
  })),
];

/**
 * Seguimiento de traspasos a otra sucursal desde el origen (SPEC-INV-003 §5.1, §6.6-6.7; IT-465): enviar parcial lo
 * autorizado y cerrar lo enviado con su diferencia. La lista de traspasos del servidor no filtra «solo a sucursal»:
 * se piden por estado y aquí se muestran solo los que tienen sucursal de destino (una página puede traer menos filas).
 */
@Component({
  selector: 'app-cierre-red',
  imports: [Boton, Insignia, ListaInv, Selector],
  template: `
    <app-lista-inv
      titulo="Seguimiento de traspasos a sucursal"
      etiquetaTabla="Seguimiento de traspasos a sucursal"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para dar seguimiento a traspasos"
      [revision]="revision()"
      tituloVacio="No hay traspasos a sucursal con ese estado"
      descripcionVacio="Aquí se envía lo autorizado y se cierra lo enviado, con la diferencia que haya."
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
        [attr.aria-label]="'Dar seguimiento al traspaso ' + t.folio"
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
export class CierreRed {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly almacenes = inject(AlmacenesDeInv);
  private readonly sucursales = inject(SucursalesDeRed);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeVer = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_INV.solicitarTraspaso) ||
      tienePermiso(this.sesion.permisos(), PERMISOS_INV.autorizarTraspaso),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly estado = signal<string | null>('enviado');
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
        `${this.almacenes.nombre(t.almacenOrigenId)} → Sucursal ${this.sucursales.nombre(t.sucursalDestinoId)}`,
    },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'lineas', encabezado: 'Productos', tipo: 'cifra', valor: (t) => t.lineas.length },
    {
      clave: 'enviadoEn',
      encabezado: 'Enviado el',
      valor: (t) => (t.enviadoEn ? mostrarFecha(t.enviadoEn) : ''),
    },
  ]);
  protected readonly claveFila = (t: Traspaso) => t.id;
  protected readonly consulta = async (p: { pagina: number; tamano: number }) => {
    const r = await this.api.listarTraspasos({
      ...p,
      estado: (this.estado() as EstadoDeTraspaso) || null,
    });
    if (!r.ok) return r;
    return {
      ...r,
      valor: { ...r.valor, datos: r.valor.datos.filter((t) => !!t.sucursalDestinoId) },
    };
  };

  constructor() {
    void this.almacenes.asegurar();
    void this.sucursales.asegurar();
  }

  protected async ver(t: Traspaso): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, { id: string }>(CierreRedDetalle, {
      titulo: `Traspaso ${t.folio}`,
      datos: { id: t.id },
      ancho: 'amplio',
      releer: () => this.lista()?.recargar(),
    });
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }
}
