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
import type { Ajuste, ClaseDeAjuste, EstadoDeAjuste } from '@nucleo/inventarios';
import { Boton, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla, OpcionSelector, Selector } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';
import { AjusteDetalle, ETIQUETA_DE_AJUSTE, TONO_DE_AJUSTE } from './ajuste-detalle';
import { AjusteFormulario } from './ajuste-formulario';
import { AlmacenesDeInv } from './almacenes.servicio';
import { persona } from './comun-inv';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  { valor: 'solicitado', etiqueta: 'Solicitados' },
  { valor: 'autorizado', etiqueta: 'Autorizados' },
  { valor: 'rechazado', etiqueta: 'Rechazados' },
];
const CLASES: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todas' },
  { valor: 'ajuste', etiqueta: 'Ajustes' },
  { valor: 'merma', etiqueta: 'Mermas' },
];

/**
 * Ajustes y mermas (IT-030; SPEC-INV-002 §5.1, FR-INV-010). Solicitar pide `inv.ajuste.solicitar`; autorizar y rechazar,
 * `inv.ajuste.autorizar`. Un ajuste nunca edita una existencia: al autorizarse genera movimientos nuevos con su origen.
 * Quien solo solicita ve sus propios ajustes (lo decide el servidor). Los ajustes de un conteo o de un traspaso no se
 * crean aquí: nacen de ellos y solo se autorizan.
 */
@Component({
  selector: 'app-ajustes',
  imports: [Boton, Insignia, ListaInv, Selector, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Ajustes y mermas"
      etiquetaTabla="Ajustes"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver ajustes"
      [revision]="revision()"
      tituloVacio="No hay ajustes con ese filtro"
      descripcionVacio="Un ajuste corrige la existencia con movimientos nuevos, después de autorizarse."
      elementos="ajustes"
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
          Solicitar ajuste
        </button>
      }
      <div filtros class="herramientas">
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
        <ui-selector etiqueta="Clase" [opciones]="clases" [(valor)]="clase" />
        <app-selector-almacen
          etiqueta="Almacén"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="almacen"
        />
      </div>
    </app-lista-inv>
    <ng-template #celdaFolio let-a>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Ver ajuste ' + a.folio"
        (click)="ver(a)"
      >
        {{ a.folio }}
      </button>
    </ng-template>
    <ng-template #celdaAlmacen let-a>{{ almacenes.nombre(a.almacenId) }}</ng-template>
    <ng-template #celdaEstado let-a>
      <ui-insignia [tono]="tono(a.estado)" [texto]="etiqueta(a.estado)" />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Ajustes {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  private readonly lista = viewChild(ListaInv);

  protected readonly puedeSolicitar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.solicitarAjuste),
  );
  protected readonly puedeVer = computed(
    () =>
      this.puedeSolicitar() || tienePermiso(this.sesion.permisos(), PERMISOS_INV.autorizarAjuste),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly clases = CLASES;
  protected readonly estado = signal<string | null>('');
  protected readonly clase = signal<string | null>('');
  protected readonly almacen = signal<string | null>('');
  protected readonly revision = computed(
    () => `${this.estado() ?? ''}|${this.clase() ?? ''}|${this.almacen() ?? ''}`,
  );
  protected etiqueta = (e: EstadoDeAjuste) => ETIQUETA_DE_AJUSTE[e];
  protected tono = (e: EstadoDeAjuste) => TONO_DE_AJUSTE[e];

  private readonly celdaFolio = viewChild<TemplateRef<{ $implicit: Ajuste }>>('celdaFolio');
  private readonly celdaAlmacen = viewChild<TemplateRef<{ $implicit: Ajuste }>>('celdaAlmacen');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Ajuste }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Ajuste>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', plantilla: this.celdaFolio() },
    {
      clave: 'clase',
      encabezado: 'Clase',
      valor: (a) => (a.clase === 'merma' ? 'Merma' : 'Ajuste'),
    },
    { clave: 'almacen', encabezado: 'Almacén', peso: 2, plantilla: this.celdaAlmacen() },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'lineas', encabezado: 'Líneas', tipo: 'cifra', valor: (a) => a.lineas.length },
    { clave: 'solicitado', encabezado: 'Solicitó', valor: (a) => persona(a.solicitadoPor) },
    {
      clave: 'solicitadoEn',
      encabezado: 'Solicitado el',
      valor: (a) => mostrarFecha(a.solicitadoEn),
    },
  ]);
  protected readonly claveFila = (a: Ajuste) => a.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarAjustes({
      ...p,
      estado: (this.estado() as EstadoDeAjuste) || null,
      clase: (this.clase() as ClaseDeAjuste) || null,
      almacenId: this.almacen() || null,
    });

  protected async solicitar(): Promise<void> {
    if (!this.puedeSolicitar()) return;
    const ref = this.superposicion.abrirPanel<Ajuste | false>(AjusteFormulario, {
      titulo: 'Solicitar ajuste',
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
    // Se relee siempre: aunque se cierre sin respuesta o tras «ya registrado», pudo quedar una solicitud nueva (IT-174).
    this.lista()?.recargar();
  }

  protected async ver(a: Ajuste): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, { id: string }>(AjusteDetalle, {
      titulo: `Ajuste ${a.folio}`,
      datos: { id: a.id },
      ancho: 'amplio',
    });
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }
}
