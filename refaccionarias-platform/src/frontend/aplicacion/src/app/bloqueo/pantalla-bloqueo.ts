import { DOCUMENT } from '@angular/common';
import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { SesionServicio } from '@nucleo';
import { Aviso, Boton } from '@ui';

/**
 * Bloqueo de pantalla (CP-CORE-53) y reautenticación (IT-013; DEC-088 a): la misma pantalla y el mismo
 * mecanismo para los dos. El bloqueo es solo manual (DEC-092: no hay bloqueo por inactividad); la reautenticación llega cuando
 * la sesión venció (10 horas o renovación rechazada) y ya no hay tokens: con la contraseña del mismo
 * usuario se abre una sesión nueva y todo sigue donde estaba. Quien no es el dueño de la sesión debe
 * cerrarla de forma explícita, y eso (tras confirmar) descarta lo capturado. Cubre la aplicación sin destruirla: la pantalla de fondo, lo
 * capturado y el servicio de atajos siguen donde estaban (el cascarón los pone `inert`). Pide la
 * contraseña de nuevo; con la correcta quita el bloqueo y devuelve el foco al control que lo tenía.
 * «Cerrar sesión» está a la mano para quien no es el dueño de la sesión.
 */
@Component({
  selector: 'app-pantalla-bloqueo',
  imports: [Aviso, Boton],
  templateUrl: './pantalla-bloqueo.html',
  styleUrl: './pantalla-bloqueo.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PantallaBloqueo implements AfterViewInit {
  protected readonly sesion = inject(SesionServicio);
  private readonly documento = inject(DOCUMENT);
  private readonly entrada = viewChild.required<ElementRef<HTMLInputElement>>('campo');

  protected readonly reautenticando = computed(() => this.sesion.estado() === 'reautenticacion');
  protected readonly contrasena = signal('');
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  /** Con 0 intentos (IT-015) la cuenta quedó bloqueada: el aviso dice cómo seguir y deja de ser un error corregible. */
  protected readonly cuentaBloqueada = signal(false);

  /** Quien tenía el foco al bloquear: se le devuelve al desbloquear. */
  private readonly previo = this.documento.activeElement as HTMLElement | null;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      if (this.previo && this.documento.contains(this.previo)) this.previo.focus();
    });
  }

  ngAfterViewInit(): void {
    this.entrada().nativeElement.focus();
  }

  protected async desbloquear(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando()) return;
    if (!this.contrasena()) {
      this.error.set('Escribe tu contraseña para continuar.');
      return;
    }
    this.error.set(null);
    this.cuentaBloqueada.set(false);
    this.enviando.set(true);
    const r = this.reautenticando()
      ? await this.sesion.reautenticar(this.contrasena())
      : await this.sesion.desbloquear(this.contrasena());
    this.enviando.set(false);
    this.contrasena.set('');
    if (!r.correcto) {
      this.cuentaBloqueada.set(r.fallo === 'cuenta-bloqueada');
      this.error.set(r.mensaje);
      this.entrada().nativeElement.focus();
    }
  }
}
