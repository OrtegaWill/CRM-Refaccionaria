import { ChangeDetectionStrategy, Component, computed, inject, type Signal } from '@angular/core';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { AVISO_SIN_CONEXION } from '@nucleo/taller';
import { Aviso } from '@ui';

/**
 * El servidor de la sucursal no responde (o su base está caída). «Sin internet» no cuenta: con el servidor arriba se
 * sigue operando (diseno-interfaz.md §8). Se llama desde un contexto de inyección.
 */
export function sinServidor(): Signal<boolean> {
  const conexion = inject(ConexionServicio);
  return computed(() => conexion.estado() === 'sin-servidor');
}

/**
 * Aviso fijo de las pantallas de taller que escriben (SPEC-TAL-003 §11; FR-TAL-048). Lo pone la pantalla de la ruta, una
 * sola vez; cada botón que escribe se bloquea con `sinServidor()` o `envio.bloqueado()`. No hay cola local.
 */
@Component({
  selector: 'app-taller-sin-conexion',
  imports: [Aviso],
  template: `
    @if (sinServidor()) {
      <ui-aviso tono="peligro" data-sin-conexion>
        {{ aviso }}. Lo capturado sigue en pantalla; los botones que guardan se habilitan cuando
        vuelva.
      </ui-aviso>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SinConexion {
  protected readonly aviso = AVISO_SIN_CONEXION;
  protected readonly sinServidor = sinServidor();
}
