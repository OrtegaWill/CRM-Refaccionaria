import { DOCUMENT } from '@angular/common';
import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
} from '@angular/core';
import { MENSAJE_TERMINAL_REVOCADA, SesionServicio } from '@nucleo';
import { Boton } from '@ui';

/**
 * Terminal revocada (DEC-090; IT-014). El servidor rechazó la PC con la sesión abierta: la
 * pantalla y lo capturado se conservan debajo (el cascarón los pone `inert`), pero ya no hay con
 * qué reautenticar, así que esta pantalla NO pide contraseña. Explica qué pasó y ofrece una sola
 * salida, el cierre explícito, que pregunta antes si hay algo capturado (DEC-088).
 */
@Component({
  selector: 'app-terminal-no-autorizada',
  imports: [Boton],
  templateUrl: './terminal-no-autorizada.html',
  styleUrl: './terminal-no-autorizada.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TerminalNoAutorizada implements AfterViewInit {
  protected readonly sesion = inject(SesionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly documento = inject(DOCUMENT);
  protected readonly mensaje = MENSAJE_TERMINAL_REVOCADA;

  ngAfterViewInit(): void {
    // El foco pasa a la única acción: lo que lo tenía abajo ya está `inert`.
    const boton = this.anfitrion.nativeElement.querySelector<HTMLElement>('button');
    (boton ?? this.documento.body).focus();
  }
}
