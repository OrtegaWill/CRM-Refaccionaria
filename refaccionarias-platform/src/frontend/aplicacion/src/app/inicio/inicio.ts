import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { Tarea } from '@nucleo/crm';
import { SuperposicionServicio } from '@ui';
import { MisPendientes } from '../crm/mis-pendientes';
import { PanelDeTarea } from '../crm/panel-tarea';
import { PantallaPendiente } from '../pantalla-pendiente/pantalla-pendiente';
import { PendientesCrmServicio } from '@nucleo/crm';

/**
 * Inicio con la bandera `crm` (IT-061): lo de siempre y, debajo, «Mis pendientes». Sin permiso de CRM el panel no se
 * pinta. Abrir una tarea abre su panel; al cerrarlo se vuelve a pedir lo que el servidor dice.
 */
@Component({
  selector: 'app-inicio',
  imports: [PantallaPendiente, MisPendientes],
  template: `
    <app-pantalla-pendiente />
    <app-mis-pendientes (abrirTarea)="abrir($event)" />
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Inicio {
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly pendientes = inject(PendientesCrmServicio);

  protected async abrir(t: Tarea): Promise<void> {
    const ref = this.superposicion.abrirPanel<Tarea, { tarea: Tarea }>(PanelDeTarea, {
      titulo: 'Tarea',
      datos: { tarea: t },
    });
    await firstValueFrom(ref.cerrado, { defaultValue: undefined });
    // Se pide siempre: tras un 409 el panel puede cerrarse sin resultado y lo visto ya no es lo vigente.
    void this.pendientes.refrescar();
  }
}
