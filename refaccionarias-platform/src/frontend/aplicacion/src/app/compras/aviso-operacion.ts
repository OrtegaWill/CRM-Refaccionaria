import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { Aviso, Boton } from '@ui';
import type { FaseDeOperacion } from './operacion';

/**
 * La operación de la que no se sabe si quedó registrada (IT-038, criterio 2). Lo único que ofrece es repetir **ese mismo**
 * envío (misma clave, mismo cuerpo) o consultar al servidor si ya está registrado: jamás enviar de nuevo con otros datos ni con
 * otra clave. Mientras dura, la pantalla que lo muestra no deja editar ni enviar otra cosa.
 */
@Component({
  selector: 'app-aviso-operacion',
  imports: [Aviso, Boton],
  template: `
    @switch (fase()) {
      @case ('por-confirmar') {
        <ui-aviso
          tono="advertencia"
          [titulo]="'No sabemos si la ' + que() + ' quedó registrada'"
          data-por-confirmar
        >
          No se recibió respuesta. No lo vuelvas a capturar: reintenta con los mismos datos o
          consulta si ya está registrada. Mientras no se confirme no se puede hacer otra cosa.
          <span class="acciones-aviso">
            @if (puedeRepetir()) {
              <button
                uiBoton
                type="button"
                variante="primario"
                data-reintentar
                (click)="reintentar.emit()"
              >
                Reintentar con los mismos datos
              </button>
            }
            <button uiBoton type="button" data-consultar (click)="consultar.emit()">
              Consultar si ya se registró
            </button>
          </span>
        </ui-aviso>
      }
      @case ('otra-pestana') {
        <ui-aviso
          tono="advertencia"
          [titulo]="'Otra pestaña tiene una ' + que() + ' en curso'"
          data-otra-pestana
        >
          {{ textoOtraPestana() }}
          <span class="acciones-aviso">
            <button uiBoton type="button" data-comprobar-otra (click)="consultar.emit()">
              Comprobar de nuevo
            </button>
          </span>
        </ui-aviso>
      }
      @case ('consultando') {
        <ui-aviso tono="informacion" data-consultando>Consultando al servidor…</ui-aviso>
      }
      @case ('no-registrada') {
        <ui-aviso
          tono="advertencia"
          [titulo]="'La ' + que() + ' no quedó registrada'"
          data-no-registrada
        >
          El servidor confirmó que no la recibió. Puedes repetirla con los mismos datos o cancelarla
          para volver a capturar.
          <span class="acciones-aviso">
            @if (puedeRepetir()) {
              <button
                uiBoton
                type="button"
                variante="primario"
                data-repetir
                (click)="reintentar.emit()"
              >
                Repetirla
              </button>
            }
            <button uiBoton type="button" data-cancelar-envio (click)="cancelar.emit()">
              Cancelarla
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
    .acciones-aviso {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
      margin-top: var(--space-2);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AvisoOperacion {
  readonly fase = input.required<FaseDeOperacion>();
  /** «recepción», «devolución», «corrección» o «compra»: el nombre de lo que se envió. */
  readonly que = input('operación');
  /** Hay un envío congelado que repetir (no es el caso tras recargar: ahí solo hay identificadores). */
  readonly puedeRepetir = input(true);
  /** Lo que se explica cuando otra pestaña tiene algo en curso: cada módulo dice qué se duplicaría. */
  readonly textoOtraPestana = input(
    'Termina o resuelve eso allá antes de capturar algo nuevo de esta compra: si no, la mercancía podría recibirse dos veces.',
  );
  readonly reintentar = output<void>();
  readonly consultar = output<void>();
  readonly cancelar = output<void>();
}
