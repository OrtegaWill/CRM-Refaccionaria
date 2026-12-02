import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { Almacen, ErrorDeApi, TipoDeAlmacen } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { AlmacenesDeInv } from './almacenes.servicio';

const TIPOS: OpcionSelector<TipoDeAlmacen>[] = [
  { valor: 'vendible', etiqueta: 'Vendible' },
  { valor: 'noVendible', etiqueta: 'No vendible (dañados y devoluciones)' },
];

/**
 * Alta y edición de un almacén (IT-030; SPEC-INV-001 §5.1; DEC-127, punto 3: hay almacén «no vendible»). La clave no
 * se edita. Nunca se borra: se desactiva con `activo: false`, y el servidor lo rechaza si aún tiene existencia.
 * Los almacenes reales del negocio son dato del cliente: nada se siembra.
 */
@Component({
  selector: 'app-almacen-formulario',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-campo
        etiqueta="Clave"
        [(valor)]="clave"
        [error]="errorClave()"
        [deshabilitado]="!!datos.almacen"
      />
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
      <ui-selector etiqueta="Tipo" [opciones]="tipos" [(valor)]="tipo" />
      @if (datos.almacen) {
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-activo
            [checked]="activo()"
            (change)="activo.set($any($event.target).checked)"
          />
          Activo
        </label>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          {{ datos.almacen ? 'Guardar cambios' : 'Crear almacén' }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlmacenFormulario {
  private readonly api = inject(InventariosServicio);
  private readonly almacenes = inject(AlmacenesDeInv);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as { almacen: Almacen | null };
  private readonly intento = new IntentoLogico();
  private readonly a = this.datos.almacen;

  protected readonly tipos = TIPOS;
  protected readonly clave = signal(this.a?.clave ?? '');
  protected readonly nombre = signal(this.a?.nombre ?? '');
  protected readonly tipo = signal<TipoDeAlmacen | null>(this.a?.tipo ?? 'vendible');
  protected readonly activo = signal(this.a?.activo ?? true);
  protected readonly errorClave = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.errorClave.set(this.a || this.clave().trim() ? null : 'Escribe la clave.');
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre.');
    const tipo = this.tipo();
    if (this.errorClave() || this.errorNombre() || !tipo) return;

    this.ocupado.set(true);
    let r;
    if (!this.a) {
      const cuerpo = { clave: this.clave().trim(), nombre: this.nombre().trim(), tipo };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearAlmacen(cuerpo, k));
    } else {
      const a = this.a;
      const cuerpo = {
        ...(this.nombre().trim() !== a.nombre ? { nombre: this.nombre().trim() } : {}),
        ...(tipo !== a.tipo ? { tipo } : {}),
        ...(this.activo() !== a.activo ? { activo: this.activo() } : {}),
        version: a.version,
      };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.editarAlmacen(a.id, cuerpo, k));
    }
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    void this.almacenes.invalidar();
    this.notificaciones.mostrar(this.a ? 'Cambios guardados' : 'Almacén creado');
    this.ref.cerrar(true);
  }
}
