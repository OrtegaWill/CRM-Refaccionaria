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
import type { Almacen } from '@nucleo/inventarios';
import { Boton, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla } from '@ui/pesados';
import { AlmacenFormulario } from './almacen-formulario';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { Ubicaciones } from './ubicaciones';

/**
 * Almacenes y ubicaciones (IT-030; SPEC-INV-001 §5.1, FR-INV-001; DEC-127, punto 3). Leer pide
 * `inv.existencia.consultar` (DEC-122, punto 4); crear, cambiar y administrar ubicaciones, `core.sucursal.administrar`.
 * Los almacenes reales y sus claves son dato del cliente: la lista vacía invita a crear el primero, sin proponer valores.
 */
@Component({
  selector: 'app-almacenes',
  imports: [Boton, Insignia, ListaInv],
  template: `
    <app-lista-inv
      titulo="Almacenes"
      etiquetaTabla="Almacenes"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar los almacenes"
      [revision]="revision()"
      tituloVacio="Todavía no hay almacenes"
      descripcionVacio="Los almacenes y sus claves son del negocio: crea el primero cuando los tengas."
      elementos="almacenes"
      (activar)="abrir($event)"
    >
      @if (puedeAdministrar()) {
        <button
          encabezado
          uiBoton
          type="button"
          variante="primario"
          data-nuevo
          (click)="abrir(null)"
        >
          Nuevo almacén
        </button>
      }
    </app-lista-inv>
    <ng-template #celdaTipo let-a>{{
      a.tipo === 'noVendible' ? 'No vendible' : 'Vendible'
    }}</ng-template>
    <ng-template #celdaEstado let-a>
      <ui-insignia
        [tono]="a.activo ? 'correcto' : 'neutra'"
        [texto]="a.activo ? 'Activo' : 'Inactivo'"
      />
    </ng-template>
    <ng-template #celdaAcciones let-a>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Ubicaciones de ' + a.nombre"
        (click)="ubicaciones(a)"
      >
        Ubicaciones
      </button>
      @if (puedeAdministrar()) {
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          [attr.aria-label]="'Editar ' + a.nombre"
          (click)="abrir(a)"
        >
          Editar
        </button>
      }
    </ng-template>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Almacenes {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.administrarAlmacenes),
  );
  protected readonly revision = signal(0);
  private readonly lista = viewChild(ListaInv);
  private readonly celdaTipo = viewChild<TemplateRef<{ $implicit: Almacen }>>('celdaTipo');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Almacen }>>('celdaEstado');
  private readonly celdaAcciones = viewChild<TemplateRef<{ $implicit: Almacen }>>('celdaAcciones');

  protected readonly columnas = computed<ColumnaTabla<Almacen>[]>(() => [
    { clave: 'clave', encabezado: 'Clave', tipo: 'codigo' },
    { clave: 'nombre', encabezado: 'Nombre', peso: 3 },
    { clave: 'tipo', encabezado: 'Tipo', plantilla: this.celdaTipo() },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', peso: 2, plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (a: Almacen) => a.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarAlmacenes(p);

  protected async abrir(almacen: Almacen | null): Promise<void> {
    if (!this.puedeAdministrar()) return;
    const ref = this.superposicion.abrirPanel<boolean, { almacen: Almacen | null }>(
      AlmacenFormulario,
      { titulo: almacen ? 'Editar almacén' : 'Nuevo almacén', datos: { almacen } },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) this.lista()?.recargar();
  }

  protected async ubicaciones(almacen: Almacen): Promise<void> {
    const ref = this.superposicion.abrirPanel<void, { almacen: Almacen }>(Ubicaciones, {
      titulo: `Ubicaciones de ${almacen.nombre}`,
      datos: { almacen },
    });
    await firstValueFrom(ref.cerrado);
  }
}
