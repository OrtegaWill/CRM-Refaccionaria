import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  signal,
} from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { OrganizacionServicio } from '../organizacion.servicio';
import type { InvitacionEmitida } from '../organizacion.tipos';
import { CODIGO_SESION_CONFIRMAR, MENSAJE_INVITAR_CANCELADO } from '../portal.mensajes';
import { ESTILOS_PORTAL } from './estilos';
import { enfocarPrimerError } from './foco';

/**
 * Invitar al administrador de la organización (SPEC-SYN-003 §6 y §7.1; `core.usuario.administrar`, sesión reciente §8.3).
 * Sin servicio de correo (T3), el código se entrega a mano: se muestra **una vez** y se olvida al salir de la pantalla.
 */
@Component({
  selector: 'app-portal-invitar',
  imports: [Aviso, Boton, Campo],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: ESTILOS_PORTAL,
  template: `
    @if (emitida(); as i) {
      <section class="tarjeta" aria-labelledby="portal-invitada" data-invitacion-unica>
        <h1 id="portal-invitada">Invitación creada</h1>
        <ui-aviso tono="advertencia" titulo="Se muestra una sola vez">
          Entrega este código a la persona invitada por un medio seguro. Al salir de esta pantalla
          ya no se podrá ver.
        </ui-aviso>
        <p class="secreto" data-codigo>{{ i.codigo }}</p>
        <p>Vence {{ fecha(i.venceEn) }}.</p>
        <div class="acciones">
          <button uiBoton type="button" (click)="emitida.set(null)">Invitar a otra persona</button>
        </div>
      </section>
    } @else {
      <form class="tarjeta" novalidate (submit)="enviar($event)" aria-labelledby="portal-invitar">
        <h1 id="portal-invitar">Invitar administrador</h1>
        @if (error(); as texto) {
          <ui-aviso tono="peligro" data-error-form>{{ texto }}</ui-aviso>
        }
        <ui-campo etiqueta="Correo" tipo="email" [(valor)]="correo" [error]="errorCorreo()" />
        <button uiBoton type="submit" variante="primario" tamano="tactil" [disabled]="enviando()">
          {{ enviando() ? 'Invitando…' : 'Invitar' }}
        </button>
      </form>
    }
  `,
})
export class InvitarAlPortal {
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly org = inject(OrganizacionServicio);
  protected readonly fecha = formatearFechaHora;
  protected readonly correo = signal('');
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorCorreo = signal<string | null>(null);
  protected readonly emitida = signal<InvitacionEmitida | null>(null);

  constructor() {
    inject(DestroyRef).onDestroy(() => this.emitida.set(null));
  }

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando()) return;
    const correo = this.correo().trim();
    this.error.set(null);
    this.errorCorreo.set(correo ? null : 'Escribe el correo de la persona que invitas.');
    if (!correo) {
      enfocarPrimerError(this.anfitrion);
      return;
    }
    this.enviando.set(true);
    const r = await this.org.invitar(correo);
    this.enviando.set(false);
    if (r.ok) {
      this.correo.set('');
      this.emitida.set(r.valor);
      return;
    }
    this.errorCorreo.set(r.error.campos?.['correo'] ?? null);
    enfocarPrimerError(this.anfitrion);
    this.error.set(
      r.error.codigo === CODIGO_SESION_CONFIRMAR ? MENSAJE_INVITAR_CANCELADO : r.error.mensaje,
    );
  }
}
