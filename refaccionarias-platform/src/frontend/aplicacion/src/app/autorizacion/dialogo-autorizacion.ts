import { ChangeDetectionStrategy, Component, OnDestroy, inject, signal } from '@angular/core';
import { AutorizacionesServicio } from '@nucleo/autorizacion/autorizaciones.servicio';
import type {
  DecisionDeAutorizacion,
  SolicitudDeAutorizacion,
} from '@nucleo/autorizacion/autorizacion.tipos';
import type { ErrorUi } from '@nucleo/administracion';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { textoDeSolicitud } from '../administracion/compartido/acciones';
import { textoDeValorConUnidad } from '../administracion/compartido/etiquetas';
import { Aviso, Boton, Campo, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';

/**
 * Diálogo de autorización de excepciones (IT-020, alcance 1; SPEC-CORE-002 §6.1). Lo abre el
 * interceptor del 428 de cualquier módulo. Dice la acción, el valor solicitado y el límite de quien
 * pide, y ofrece dos caminos:
 * - **Autorizar aquí:** el autorizador captura su nombre de acceso y su contraseña, en esta terminal,
 *   sin cerrar la sesión de quien pide; se aprueba con `credenciales`. Un 401 es siempre el mismo
 *   mensaje (no revela quién existe) y cuenta para el bloqueo de esa cuenta (DEC-085).
 * - **Dejar pendiente:** la solicitud queda en la bandeja de otra persona.
 * Las credenciales viven solo en los campos mientras el diálogo está abierto: se borran al enviar, ante
 * cualquier error y al cerrar. Nada de esto se guarda ni se deja en el estado del componente.
 */
@Component({
  selector: 'app-dialogo-autorizacion',
  imports: [Aviso, Boton, Campo],
  template: `
    @if (solicitud.reservada) {
      <div class="formulario" data-reservada>
        <p class="texto" data-resumen>
          Otra persona debe autorizar esta operación. La solicitud queda en su bandeja; cuando la
          autorice, vuelve a guardar con los mismos datos y la operación termina.
        </p>
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-cancelar
            (click)="cerrar({ decision: 'cancelada' })"
          >
            Cancelar
          </button>
          <button
            uiBoton
            type="button"
            variante="primario"
            data-pendiente
            (click)="cerrar({ decision: 'pendiente' })"
          >
            Esperar a otra persona
          </button>
        </div>
      </div>
    } @else {
      <form class="formulario" novalidate autocomplete="off" (submit)="autorizar($event)">
        <p class="texto" data-resumen>
          Esta acción sale de tu política y necesita la autorización de una persona con permiso y
          con un límite suficiente.
        </p>
        <dl class="datos" data-solicitud>
          <div>
            <dt>Acción</dt>
            <dd data-accion>{{ texto(solicitud) }}</dd>
          </div>
          @for (d of solicitud.detalles ?? []; track $index) {
            <div data-detalles>
              <dt>{{ d.etiqueta }}</dt>
              <dd>{{ d.valor }}</dd>
            </div>
          }
          <div>
            <dt>Valor solicitado</dt>
            <dd data-valor>{{ valor(solicitud.valorSolicitado ?? 0) }}</dd>
          </div>
          <div>
            <dt>Tu límite</dt>
            <dd data-limite>{{ valor(solicitud.limiteUsuario ?? 0) }}</dd>
          </div>
        </dl>

        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }

        @if (!terminada()) {
          <fieldset class="autorizador">
            <legend>Autorizar aquí</legend>
            <p class="texto">
              El autorizador escribe su acceso y su contraseña en esta terminal. Tu sesión no se
              cierra.
            </p>
            <ui-campo
              etiqueta="Acceso del autorizador"
              [(valor)]="acceso"
              [error]="errorAcceso()"
            />
            <ui-campo
              etiqueta="Contraseña del autorizador"
              tipo="password"
              [(valor)]="contrasena"
              [error]="errorContrasena()"
            />
            @if (solicitud.motivoRequerido) {
              <ui-campo
                etiqueta="Motivo (obligatorio)"
                [(valor)]="motivo"
                [error]="errorMotivo()"
              />
            }
          </fieldset>
        }

        @if (!terminada()) {
          <p class="texto" data-ayuda-espera>
            Si eliges «Esperar a otra persona», la solicitud queda en su bandeja. Cuando la
            autorice, vuelve a guardar con los mismos datos y la operación termina.
          </p>
        }

        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-cancelar
            [disabled]="ocupado()"
            (click)="cerrar({ decision: 'cancelada' })"
          >
            Cancelar
          </button>
          @if (!terminada()) {
            <button
              uiBoton
              type="button"
              data-pendiente
              [disabled]="ocupado()"
              (click)="cerrar({ decision: 'pendiente' })"
            >
              Esperar a otra persona
            </button>
            <button uiBoton type="submit" variante="primario" data-autorizar [disabled]="ocupado()">
              Autorizar
            </button>
          }
        </div>
      </form>
    }
  `,
  host: { '(keydown.escape)': 'bloquearEscMientrasOcupa($event)' },
  // Con 1280x720 el diálogo mide más que la ventana: el cuerpo se desplaza y los botones quedan pegados al borde de abajo.
  styles: `
    :host {
      scroll-padding-bottom: calc(var(--space-12, 4rem) + var(--space-4));
    }
    .acciones {
      position: sticky;
      bottom: calc(-1 * var(--space-4));
      z-index: 1;
      margin-top: var(--space-3);
      padding-top: var(--space-3);
      border-top: 1px solid var(--border);
      background: var(--surface);
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../administracion/compartido/estilos-control.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DialogoDeAutorizacion implements OnDestroy {
  private readonly api = inject(AutorizacionesServicio);
  private readonly ref = inject<RefSuperposicion<DecisionDeAutorizacion>>(RefSuperposicion);
  protected readonly solicitud = inject(DATOS_SUPERPOSICION) as SolicitudDeAutorizacion;
  /** Una sola clave por intento: el reintento tras un corte de red reutiliza la misma. */
  private readonly intento = new IntentoLogico();

  protected readonly acceso = signal('');
  protected readonly contrasena = signal('');
  protected readonly motivo = signal('');
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly errorAcceso = signal<string | null>(null);
  protected readonly errorContrasena = signal<string | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  /** Ya no se puede autorizar esta solicitud (venció o ya se resolvió): solo queda cerrar. */
  protected readonly terminada = signal(false);

  /** Con la aprobación en vuelo, Esc no cierra: la decisión llegaría antes que la respuesta del servidor. */
  protected bloquearEscMientrasOcupa(evento: Event): void {
    if (this.ocupado()) evento.stopPropagation();
  }

  protected readonly texto = textoDeSolicitud;

  protected valor(n: number): string {
    return textoDeValorConUnidad(n, this.solicitud.unidad);
  }

  protected cerrar(decision: DecisionDeAutorizacion): void {
    this.borrarCredenciales();
    this.ref.cerrar(decision);
  }

  ngOnDestroy(): void {
    this.borrarCredenciales();
  }

  private borrarCredenciales(): void {
    this.acceso.set('');
    this.contrasena.set('');
  }

  protected async autorizar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.terminada()) return;
    this.error.set(null);
    const acceso = this.acceso().trim();
    const contrasena = this.contrasena();
    const motivo = this.motivo().trim();
    this.errorAcceso.set(acceso ? null : 'Escribe el acceso del autorizador.');
    this.errorContrasena.set(contrasena ? null : 'Escribe la contraseña del autorizador.');
    this.errorMotivo.set(
      this.solicitud.motivoRequerido && !motivo ? 'Escribe el motivo de la autorización.' : null,
    );
    if (this.errorAcceso() || this.errorContrasena() || this.errorMotivo()) return;

    this.ocupado.set(true);
    // Las credenciales solo existen en este cuerpo, que se arma aquí y se suelta al terminar.
    const r = await this.intento.ejecutar({ acceso, contrasena, motivo }, (clave) =>
      this.api.aprobar(
        this.solicitud.solicitudId,
        {
          credenciales: { nombreAcceso: acceso, contrasena },
          ...(motivo ? { motivo } : {}),
        },
        clave,
      ),
    );
    this.ocupado.set(false);
    // Pase lo que pase, la contraseña no se queda en pantalla.
    this.borrarCredenciales();
    if (r.ok) {
      this.ref.cerrar({ decision: 'autorizada', autorizacionId: r.valor.id });
      return;
    }
    this.error.set(r.error);
    // Una solicitud resuelta, vencida o inexistente no se puede volver a intentar aquí.
    if (r.error.clase === 'conflicto' || r.error.clase === 'no-existe') this.terminada.set(true);
  }
}
