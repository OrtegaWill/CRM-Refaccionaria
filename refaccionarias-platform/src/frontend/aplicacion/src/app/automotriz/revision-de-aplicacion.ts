import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import type { Aplicacion, ErrorDeApi } from '@nucleo/automotriz';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { describirVehiculo } from './comun-aut';

/**
 * Revisión de una aplicación (SPEC-AUT-001 §5.1 y §9; BR-AUT-007): una persona confirma que la parte sirve para ese
 * vehículo y la marca «verificar» desaparece. Queda en bitácora quién y cuándo. Es una decisión humana: no hay
 * revisión masiva ni automática. La nota es opcional.
 */
@Component({
  selector: 'app-revision-de-aplicacion',
  imports: [Aviso, Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="revisar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <p class="texto" data-resumen>
        <strong>{{ a.parte.numero }}</strong> · {{ a.parte.descripcion ?? '' }}<br />
        {{ describir(a.configuracion) }}
      </p>
      <p class="ayuda">
        Al revisarla confirmas que esta parte sirve para este vehículo. Queda registrado quién y
        cuándo.
      </p>
      <ui-campo etiqueta="Nota (opcional)" [(valor)]="nota" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          Marcar como revisada
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RevisionDeAplicacion {
  private readonly api = inject(AutomotrizServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly a = (inject(DATOS_SUPERPOSICION) as { aplicacion: Aplicacion }).aplicacion;
  private readonly intento = new IntentoLogico();
  protected readonly describir = describirVehiculo;
  protected readonly nota = signal('');
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);

  protected async revisar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.ocupado.set(true);
    const cuerpo = {
      ...(this.nota().trim() ? { nota: this.nota().trim() } : {}),
      version: this.a.version,
    };
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.revisarAplicacion(this.a.id, cuerpo, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Aplicación revisada');
    this.ref.cerrar(true);
  }
}
