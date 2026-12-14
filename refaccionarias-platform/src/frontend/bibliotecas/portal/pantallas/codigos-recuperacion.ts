import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { PortalServicio } from '../portal.servicio';
import { ESTILOS_PORTAL } from './estilos';

/**
 * Códigos de recuperación nuevos (SPEC-SYN-003 §8.3): los anteriores dejan de servir. Se muestran **una vez** y se olvidan
 * al salir de la pantalla o al decir que ya se guardaron.
 */
@Component({
  selector: 'app-portal-codigos-recuperacion',
  imports: [Aviso, Boton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: ESTILOS_PORTAL,
  template: `
    <section class="tarjeta" aria-labelledby="portal-codigos">
      <h1 id="portal-codigos">Códigos de recuperación</h1>
      @if (error(); as texto) {
        <ui-aviso tono="peligro">{{ texto }}</ui-aviso>
      }
      @if (codigos(); as lista) {
        <ui-aviso tono="advertencia" titulo="Se muestran una sola vez">
          Guárdalos en un lugar seguro. Cada uno sirve una vez si pierdes tu aplicación de códigos.
        </ui-aviso>
        <ol class="secreto" data-codigos>
          @for (c of lista; track c) {
            <li>{{ c }}</li>
          }
        </ol>
        <button uiBoton type="button" variante="primario" (click)="codigos.set(null)">
          Ya los guardé
        </button>
      } @else {
        <p>Al generar códigos nuevos, los anteriores dejan de servir.</p>
        <button
          uiBoton
          type="button"
          variante="primario"
          [disabled]="generando()"
          (click)="generar()"
        >
          {{ generando() ? 'Generando…' : 'Generar códigos nuevos' }}
        </button>
      }
    </section>
  `,
})
export class CodigosDeRecuperacion {
  private readonly portal = inject(PortalServicio);
  protected readonly codigos = signal<readonly string[] | null>(null);
  protected readonly generando = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    inject(DestroyRef).onDestroy(() => this.codigos.set(null));
  }

  protected async generar(): Promise<void> {
    if (this.generando()) return;
    this.generando.set(true);
    this.error.set(null);
    const r = await this.portal.codigosNuevos();
    this.generando.set(false);
    if (r.ok) this.codigos.set(r.valor);
    else this.error.set(r.error.mensaje);
  }
}
