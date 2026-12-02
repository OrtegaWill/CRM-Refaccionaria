import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Aviso, Boton } from '@ui';
import type { ControladorDeCobro } from './cobro';

/**
 * El cobro del que no se sabe si quedó registrado (IT-033, criterio 3). Lo único que ofrece es repetir **ese mismo** envío
 * (misma clave, mismo cuerpo) o consultar al servidor si ya está: jamás cobrar de nuevo con otros datos ni con otra clave.
 */
@Component({
  selector: 'app-envio-sin-respuesta',
  imports: [Aviso, Boton],
  template: `
    @switch (controlador().fase()) {
      @case ('por-confirmar') {
        <ui-aviso
          tono="advertencia"
          titulo="No sabemos si el cobro quedó registrado"
          data-por-confirmar
        >
          No se recibió respuesta. No vuelvas a cobrar: reintenta con los mismos datos o consulta si
          ya está registrado.
          <span class="acciones">
            @if (controlador().hayEnvio) {
              <button
                uiBoton
                type="button"
                variante="primario"
                data-reintentar
                (click)="reintentar()"
              >
                Reintentar con los mismos datos
              </button>
            }
            <button uiBoton type="button" data-consultar (click)="consultar()">
              Consultar si ya se registró
            </button>
          </span>
        </ui-aviso>
      }
      @case ('consultando') {
        <ui-aviso tono="informacion" data-consultando>Consultando al servidor…</ui-aviso>
      }
      @case ('no-registrado') {
        <ui-aviso tono="advertencia" titulo="El cobro no quedó registrado" data-no-registrado>
          El servidor confirmó que no recibió ese cobro. Puedes repetirlo con los mismos datos o
          cancelarlo para volver a capturar.
          <span class="acciones">
            @if (controlador().hayEnvio) {
              <button uiBoton type="button" variante="primario" data-repetir (click)="reintentar()">
                Repetir el cobro
              </button>
            }
            <button
              uiBoton
              type="button"
              data-cancelar-envio
              (click)="controlador().cancelarEnvio()"
            >
              Cancelar el cobro
            </button>
          </span>
        </ui-aviso>
      }
    }
  `,
  styles: `
    :host {
      display: block;
    }
    .acciones {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
      margin-top: var(--space-2);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EnvioSinRespuesta {
  readonly controlador = input.required<ControladorDeCobro>();

  protected reintentar(): void {
    void this.controlador().reintentar();
  }
  protected consultar(): void {
    void this.controlador().consultar();
  }
}
