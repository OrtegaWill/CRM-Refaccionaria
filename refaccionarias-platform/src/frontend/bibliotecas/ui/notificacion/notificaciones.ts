import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { LucideX } from '@lucide/angular';
import { Boton } from '../boton/boton';
import { NotificacionServicio } from './notificacion.servicio';

/**
 * Contenedor de notificaciones breves: la región `aria-live="polite"` que las anuncia. La región
 * existe siempre (los lectores de pantalla solo anuncian cambios en una región ya presente) y
 * nunca toma el foco. La aplicación lo pone una vez, por ejemplo en el cascarón:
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
  protected readonly iconoCerrar = LucideX;
}
