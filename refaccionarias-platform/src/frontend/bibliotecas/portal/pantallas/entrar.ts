import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { MENSAJES_PORTAL, CODIGO_SESION_REQUERIDA } from '../portal.mensajes';
import { PortalServicio } from '../portal.servicio';
import { SesionDelPortal } from '../sesion-del-portal';
import { ESTILOS_PORTAL } from './estilos';
import { enfocarPrimerError } from './foco';

/** Entrar al portal con correo y contraseña (SPEC-SYN-003 §8.2). La contraseña no se conserva tras enviarla. */
@Component({
  selector: 'app-portal-entrar',
  imports: [Aviso, Boton, Campo, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: ESTILOS_PORTAL,
  template: `
    <form class="tarjeta" novalidate (submit)="enviar($event)" aria-labelledby="portal-entrar">
      <h1 id="portal-entrar">Entrar al portal</h1>
      @if (motivo(); as texto) {
        <ui-aviso tono="informacion">{{ texto }}</ui-aviso>
      }
      @if (error(); as texto) {
        <ui-aviso tono="peligro">{{ texto }}</ui-aviso>
      }
      <ui-campo etiqueta="Correo" tipo="email" [(valor)]="correo" [error]="errorCorreo()" />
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
        {{ enviando() ? 'Entrando…' : 'Entrar' }}
      </button>
      <a routerLink="../invitacion">Tengo un código de invitación</a>
    </form>
  `,
})
export class EntrarAlPortal {
  private readonly portal = inject(PortalServicio);
  protected readonly sesion = inject(SesionDelPortal);
  private readonly router = inject(Router);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly ruta = inject(ActivatedRoute);

  protected readonly correo = signal('');
  protected readonly contrasena = signal('');
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorCorreo = signal<string | null>(null);
  protected readonly errorContrasena = signal<string | null>(null);
  protected readonly motivo = computed(() =>
    this.sesion.motivo() === 'requerida' || this.sesion.motivo() === 'marca'
      ? MENSAJES_PORTAL[CODIGO_SESION_REQUERIDA]
      : null,
  );

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando()) return;
    this.error.set(null);
    this.errorCorreo.set(this.correo().trim() ? null : 'Escribe tu correo.');
    this.errorContrasena.set(this.contrasena() ? null : 'Escribe tu contraseña.');
    if (this.errorCorreo() || this.errorContrasena()) {
      enfocarPrimerError(this.anfitrion);
      return;
    }
    this.enviando.set(true);
    const r = await this.portal.entrar(this.correo().trim(), this.contrasena());
    this.enviando.set(false);
    this.contrasena.set('');
    if (r.ok) await this.router.navigate(['../segundo-factor'], { relativeTo: this.ruta });
    else this.error.set(r.error.mensaje);
  }
}
