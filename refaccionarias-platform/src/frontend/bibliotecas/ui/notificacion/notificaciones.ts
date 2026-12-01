import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { LucideX } from '@lucide/angular';
import { Boton } from '../boton/boton';
import { NotificacionServicio } from './notificacion.servicio';

/**
 * Contenedor de notificaciones breves: la región `aria-live="polite"` que las anuncia. La región
 * existe siempre (los lectores de pantalla solo anuncian cambios en una región ya presente) y
 * nunca toma el foco. Con el cursor o el foco encima, el tiempo se detiene (SC-007). La aplicación lo pone una vez, por ejemplo en el cascarón:
 * `<ui-notificaciones />`.
 */
@Component({
  selector: 'ui-notificaciones',
  imports: [Boton],
  templateUrl: './notificaciones.html',
  styleUrl: './notificaciones.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Notificaciones {
  protected readonly servicio = inject(NotificacionServicio);
  protected readonly visibles = computed(() => {
    const n = this.servicio.actual();
    return n ? [n] : [];
  });
  /** El «+N» no se lee solo: el lector de pantalla oye qué significa. */
  protected readonly textoEspera = computed(() => {
    const n = this.servicio.enEspera();
    return n === 1 ? 'Hay 1 notificación más en espera' : `Hay ${n} notificaciones más en espera`;
  });
  protected readonly iconoCerrar = LucideX;
}
