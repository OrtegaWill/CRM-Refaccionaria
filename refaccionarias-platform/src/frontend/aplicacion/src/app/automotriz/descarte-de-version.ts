import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import type { ErrorDeApi, VersionDeCatalogo } from '@nucleo/automotriz';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';

/**
 * Descarte de una versión (SPEC-AUT-001 §5.1 y §8): pide el motivo, que es obligatorio. Lo cargado queda inactivo e
 * ignorado, sin borrado físico; una versión activa no se descarta.
 */
@Component({
  selector: 'app-descarte-de-version',
  imports: [Aviso, Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="descartar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <p class="texto">
        ¿Descartar la versión {{ v.numero }} ({{ v.nombreArchivo }})? Lo cargado queda inactivo y se
        ignora; se conserva su historial.
      </p>
      <ui-campo etiqueta="Motivo" [(valor)]="motivo" [error]="errorMotivo()" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="destructivo" [disabled]="ocupado()">
          Descartar versión
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DescarteDeVersion {
  private readonly api = inject(AutomotrizServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly v = (inject(DATOS_SUPERPOSICION) as { version: VersionDeCatalogo }).version;
  private readonly intento = new IntentoLogico();
  protected readonly motivo = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  protected async descartar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const motivo = this.motivo().trim();
    this.errorMotivo.set(motivo ? null : 'Escribe el motivo del descarte.');
    if (!motivo) return;
    this.ocupado.set(true);
    const cuerpo = { motivo, version: this.v.version };
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.descartarVersion(this.v.id, cuerpo, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      // Un 409 dice que la versión ya cambió de estado: se dice y se cierra para releer la lista.
      if (r.error.clase === 'conflicto') {
        this.notificaciones.mostrar(r.error.mensaje);
        this.ref.cerrar(true);
        return;
      }
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Versión descartada');
    this.ref.cerrar(true);
  }
}
