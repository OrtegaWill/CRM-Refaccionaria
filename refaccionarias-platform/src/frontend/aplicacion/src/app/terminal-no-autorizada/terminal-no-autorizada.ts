import { DOCUMENT } from '@angular/common';
import {
  AfterViewInit,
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
  CapturaServicio,
  DispositivoServicio,
  MENSAJE_NO_SE_PUDO_BORRAR,
  MENSAJE_TERMINAL_REVOCADA,
  SesionServicio,
} from '@nucleo';
import { EquipoServicio } from '@nucleo/dispositivo/equipo.servicio';
import { Aviso, Boton } from '@ui';
import { AVISO_DE_MOTIVO } from '../equipo-no-autorizado/equipo-no-autorizado';

/**
 * Terminal no autorizada (DEC-090; IT-014). El servidor rechazó la PC con la sesión abierta: la
 * pantalla y lo capturado se conservan debajo (el cascarón los pone `inert`), pero ya no hay con
 * qué reautenticar, así que esta pantalla NO pide contraseña. Explica qué pasó y ofrece el cierre
 * explícito, que pregunta antes si hay algo capturado (DEC-088).
 *
 * Con la bandera `pcConParDeClaves` (IT-017) ofrece además «Activar de nuevo», para una PC revocada:
 * borra la identidad local y vuelve a la pantalla de activación. Solo después de confirmar, y lo
 * capturado se conserva hasta ese momento. Solo se ofrece si el 403 trae `motivo` `revocada` o
 * `no-reconocida`; con `suspendida` se explica que el administrador debe reactivar la PC.
 */
@Component({
  selector: 'app-terminal-no-autorizada',
  imports: [Aviso, Boton],
  templateUrl: './terminal-no-autorizada.html',
  styleUrl: './terminal-no-autorizada.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TerminalNoAutorizada implements AfterViewInit {
  protected readonly sesion = inject(SesionServicio);
  protected readonly dispositivo = inject(DispositivoServicio);
  private readonly equipo = inject(EquipoServicio);
  private readonly captura = inject(CapturaServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly documento = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  protected readonly mensaje = MENSAJE_TERMINAL_REVOCADA;
  /**
   * IT-850: el equipo entró por su certificado. Borrar una identidad del navegador no le sirve: se explica el motivo y
   * no se ofrece «Activar de nuevo».
   */
  protected readonly avisoDeEquipo = computed(() => {
    if (this.equipo.estado() !== 'autorizado') return null;
    const m = this.sesion.motivoTerminal();
    return m ? AVISO_DE_MOTIVO[m] : null;
  });
  /** `Activar de nuevo` solo si la PC está revocada o el servidor no la reconoce (SPEC-SYN-001 §5). */
  protected readonly puedeActivarDeNuevo = computed(
    () =>
      this.dispositivo.habilitado &&
      this.equipo.estado() !== 'autorizado' &&
      (this.sesion.motivoTerminal() === 'revocada' ||
        this.sesion.motivoTerminal() === 'no-reconocida'),
  );
  /** Suspendida: la sale el administrador reactivándola; no hay que activar otra vez. */
  protected readonly suspendida = computed(
    () =>
      this.dispositivo.habilitado &&
      this.equipo.estado() !== 'autorizado' &&
      this.sesion.motivoTerminal() === 'suspendida',
  );

  protected readonly confirmando = signal(false);
  protected readonly borrando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly hayCaptura = signal(false);

  ngAfterViewInit(): void {
    // El foco pasa a la única acción: lo que lo tenía abajo ya está `inert`.
    this.enfocar('button');
  }

  protected pedirActivarDeNuevo(): void {
    this.hayCaptura.set(this.captura.hay());
    this.error.set(null);
    this.confirmando.set(true);
    // El foco cae en lo que NO destruye nada.
    afterNextRender(() => this.enfocar('[data-seguir]'), { injector: this.injector });
  }

  protected seguirAqui(): void {
    this.confirmando.set(false);
    afterNextRender(() => this.enfocar('button'), { injector: this.injector });
  }

  protected async activarDeNuevo(): Promise<void> {
    if (this.borrando()) return;
    this.borrando.set(true);
    this.error.set(null);
    await this.dispositivo.olvidar();
    this.borrando.set(false);
    if (this.dispositivo.requiereActivacion()) {
      // Sin identidad no hay sesión que conservar: la aplicación muestra la activación.
      this.sesion.cerrarLocal('usuario');
    } else {
      this.error.set(MENSAJE_NO_SE_PUDO_BORRAR);
    }
  }

  private enfocar(selector: string): void {
    const el = this.anfitrion.nativeElement.querySelector<HTMLElement>(selector);
    (el ?? this.documento.body).focus();
  }
}
