import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
} from '@angular/core';
import {
  MENSAJE_NO_SE_PUDO_BORRAR,
  MENSAJE_SESION_VENCIDA,
  MENSAJE_TERMINAL,
} from '@nucleo/sesion/mensajes';
import { DispositivoServicio } from '@nucleo/dispositivo/dispositivo.servicio';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';

/**
 * Pantalla de inicio de sesión (IT-012; SPEC-CORE-001, paso 7). Pide usuario y contraseña, sin
 * recordar nada: nada se guarda en el navegador. El mensaje de rechazo es el del catálogo y es el
 * mismo para cualquier causa: no revela si el usuario existe. Una terminal no autorizada
 * (403) tiene un mensaje distinto, porque ahí no hay nada que adivinar.
 */
@Component({
  selector: 'app-inicio-sesion',
  imports: [Aviso, Boton, Campo],
  templateUrl: './inicio-sesion.html',
  styleUrl: './inicio-sesion.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InicioSesion {
  private readonly sesion = inject(SesionServicio);
  private readonly dispositivo = inject(DispositivoServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);

  protected readonly usuario = signal('');
  protected readonly contrasena = signal('');
  protected readonly enviando = signal(false);
  /** Error que bloquea el envío. */
  protected readonly error = signal<string | null>(null);
  protected readonly errorUsuario = signal<string | null>(null);
  protected readonly errorContrasena = signal<string | null>(null);
  /**
   * El servidor dijo que esta PC está revocada o no la reconoce (403 con `motivo`): se ofrece activarla
   * de nuevo, porque desde aquí no hay otra salida (IT-017). Suspendida: solo el administrador.
   */
  protected readonly motivoPc = signal<'suspendida' | 'revocada' | 'no-reconocida' | null>(null);
  protected readonly puedeActivarDeNuevo = computed(
    () =>
      this.dispositivo.habilitado &&
      (this.motivoPc() === 'revocada' || this.motivoPc() === 'no-reconocida'),
  );
  protected readonly suspendidaPc = computed(
    () => this.dispositivo.habilitado && this.motivoPc() === 'suspendida',
  );
  protected readonly confirmandoReactivacion = signal(false);

  /** Aviso de por qué se volvió aquí (sesión vencida o terminal rechazada), si fue ese el caso. */
  protected readonly motivo = () => {
    switch (this.sesion.motivoCierre()) {
      case 'vencida':
        return MENSAJE_SESION_VENCIDA;
      case 'terminal':
        return MENSAJE_TERMINAL;
      default:
        return null;
    }
  };

  /** Borra la identidad local (tras la confirmación) y la aplicación vuelve a pedir la activación. */
  protected async activarDeNuevo(): Promise<void> {
    this.error.set(null);
    await this.dispositivo.olvidar();
    this.confirmandoReactivacion.set(false);
    if (!this.dispositivo.requiereActivacion()) {
      // Igual que en terminal-no-autorizada: si no se pudo borrar, no se finge un borrado.
      this.error.set(MENSAJE_NO_SE_PUDO_BORRAR);
      return;
    }
    this.motivoPc.set(null);
  }

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando()) return;
    this.error.set(null);
    this.errorUsuario.set(this.usuario().trim() ? null : 'Escribe tu usuario.');
    this.errorContrasena.set(this.contrasena() ? null : 'Escribe tu contraseña.');
    if (this.errorUsuario() || this.errorContrasena()) {
      this.enfocar('[aria-invalid="true"]');
      return;
    }

    this.enviando.set(true);
    const resultado = await this.sesion.iniciar(this.usuario().trim(), this.contrasena());
    this.enviando.set(false);
    // Con éxito la aplicación cambia de pantalla; con error, la contraseña no se conserva.
    this.contrasena.set('');
    this.motivoPc.set(
      !resultado.correcto && resultado.fallo === 'terminal' ? (resultado.motivo ?? null) : null,
    );
    this.confirmandoReactivacion.set(false);
    if (!resultado.correcto) {
      this.error.set(resultado.mensaje);
      // La contraseña quedó vacía: el foco vuelve a ella para reescribirla.
      this.enfocar('input[type="password"]');
    }
  }

  /** Mueve el foco al primer control que cumple el selector, cuando ya se pintó el error. */
  private enfocar(selector: string): void {
    afterNextRender(
      () => this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus(),
      { injector: this.injector },
    );
  }
}
