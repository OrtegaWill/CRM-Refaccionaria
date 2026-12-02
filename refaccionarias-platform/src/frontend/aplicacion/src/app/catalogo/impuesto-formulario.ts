import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { ErrorDeApi, Impuesto } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { aDecimal } from '../ter-cat/comun';

/**
 * Alta y edición de un impuesto (IT-029, C6; SPEC-CAT-001 §5.1). La tasa es un porcentaje de 0 a 100. La clave no se
 * edita. Nunca se borra: se desactiva con `activo: false`.
 */
@Component({
  selector: 'app-impuesto-formulario',
  imports: [Aviso, Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <ui-campo
        etiqueta="Clave"
        [(valor)]="clave"
        [error]="errorClave()"
        [deshabilitado]="!!datos.impuesto"
      />
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
      <ui-campo etiqueta="Tasa (%)" [(valor)]="tasa" [error]="errorTasa()" />
      @if (datos.impuesto) {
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
          {{ datos.impuesto ? 'Guardar cambios' : 'Crear impuesto' }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImpuestoFormulario {
  private readonly api = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as { impuesto: Impuesto | null };
  private readonly intento = new IntentoLogico();
  private readonly i = this.datos.impuesto;

  protected readonly clave = signal(this.i?.clave ?? '');
  protected readonly nombre = signal(this.i?.nombre ?? '');
  protected readonly tasa = signal(this.i ? String(this.i.tasa) : '');
  protected readonly activo = signal(this.i?.activo ?? true);
  protected readonly errorClave = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorTasa = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const tasa = aDecimal(this.tasa());
    this.errorClave.set(this.i || this.clave().trim() ? null : 'Escribe la clave.');
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre.');
    this.errorTasa.set(tasa === null || tasa > 100 ? 'La tasa es un porcentaje de 0 a 100.' : null);
    if (this.errorClave() || this.errorNombre() || this.errorTasa() || tasa === null) return;

    this.ocupado.set(true);
    let r;
    if (!this.i) {
      const cuerpo = { clave: this.clave().trim(), nombre: this.nombre().trim(), tasa };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearImpuesto(cuerpo, k));
    } else {
      const i = this.i;
      const cuerpo = {
        ...(this.nombre().trim() !== i.nombre ? { nombre: this.nombre().trim() } : {}),
        ...(tasa !== i.tasa ? { tasa } : {}),
        ...(this.activo() !== i.activo ? { activo: this.activo() } : {}),
        version: i.version,
      };
      r = await this.intento.ejecutar(cuerpo, (k) => this.api.editarImpuesto(i.id, cuerpo, k));
    }
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(this.i ? 'Cambios guardados' : 'Impuesto creado');
    this.ref.cerrar(true);
  }
}
