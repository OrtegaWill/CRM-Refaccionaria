import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { PortalServicio } from '../portal.servicio';
import type { InvitacionAceptada } from '../portal.tipos';
import { SesionDelPortal } from '../sesion-del-portal';
import { ESTILOS_PORTAL } from './estilos';
import { enfocarPrimerError } from './foco';

/**
 * Aceptar una invitación (SPEC-SYN-003 §11): código, nombre y contraseña. El código se escribe o se pega; no viaja en la
 * dirección (D3). El secreto y el enlace `otpauth` se muestran **una vez** y se olvidan al salir de la pantalla (D2).
 */
@Component({
  selector: 'app-portal-aceptar-invitacion',
  imports: [Aviso, Boton, Campo, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: ESTILOS_PORTAL,
  template: `
    @if (aceptada(); as a) {
      <section class="tarjeta" aria-labelledby="portal-invitacion-lista" data-secreto-unico>
        <h1 id="portal-invitacion-lista">Cuenta creada</h1>
        <ui-aviso tono="advertencia" titulo="Se muestra una sola vez">
          Agregue este secreto a su aplicación de códigos ahora. Al salir de esta pantalla ya no se
          podrá ver.
        </ui-aviso>
        <p>Correo: {{ a.correo }}</p>
        <p>Secreto:</p>
        <p class="secreto" data-secreto>{{ a.secreto }}</p>
        <a [href]="a.enlace" data-enlace>Abrir en la aplicación de códigos</a>
        <a routerLink="../entrar">Ya lo agregué: entrar</a>
      </section>
    } @else {
      <form
        class="tarjeta"
        novalidate
        (submit)="enviar($event)"
        aria-labelledby="portal-invitacion"
      >
        <h1 id="portal-invitacion">Aceptar invitación</h1>
        @if (error(); as texto) {
          <ui-aviso tono="peligro">{{ texto }}</ui-aviso>
        }
        <ui-campo etiqueta="Código de invitación" [(valor)]="codigo" [error]="errorCodigo()" />
        <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errorNombre()" />
        <ui-campo
          etiqueta="Contraseña"
          tipo="password"
          [(valor)]="contrasena"
          [error]="errorContrasena()"
        />
        <button
          uiBoton
          type="submit"
          variante="primario"
          tamano="tactil"
          [disabled]="enviando() || sesion.enEspera()"
        >
          {{ enviando() ? 'Creando…' : 'Crear mi cuenta' }}
        </button>
        <a routerLink="../entrar">Ya tengo cuenta</a>
      </form>
    }
  `,
})
export class AceptarInvitacion {
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly portal = inject(PortalServicio);
  protected readonly sesion = inject(SesionDelPortal);

  protected readonly codigo = signal('');
  protected readonly nombre = signal('');
  protected readonly contrasena = signal('');
  protected readonly enviando = signal(false);
  protected readonly aceptada = signal<InvitacionAceptada | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly errorCodigo = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorContrasena = signal<string | null>(null);

  constructor() {
    inject(DestroyRef).onDestroy(() => this.aceptada.set(null));
  }

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando()) return;
    this.error.set(null);
    this.errorCodigo.set(this.codigo().trim() ? null : 'Escriba o pegue el código de invitación.');
    this.errorNombre.set(this.nombre().trim() ? null : 'Escriba su nombre.');
    this.errorContrasena.set(this.contrasena() ? null : 'Escriba una contraseña.');
    if (this.errorCodigo() || this.errorNombre() || this.errorContrasena()) {
      enfocarPrimerError(this.anfitrion);
      return;
    }
    this.enviando.set(true);
    const r = await this.portal.aceptarInvitacion(
      this.codigo().trim(),
      this.nombre().trim(),
      this.contrasena(),
    );
    this.enviando.set(false);
    this.contrasena.set('');
    if (r.ok) {
      this.codigo.set('');
      this.aceptada.set(r.valor);
      return;
    }
    const campos = r.error.campos ?? {};
    this.errorNombre.set(campos['nombre'] ?? null);
    this.errorContrasena.set(campos['contrasena'] ?? null);
    this.error.set(r.error.mensaje);
    enfocarPrimerError(this.anfitrion);
  }
}
