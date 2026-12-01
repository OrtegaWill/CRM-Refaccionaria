import { DOCUMENT } from '@angular/common';
import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  signal,
} from '@angular/core';
import { ENTORNO, MENSAJE_CAMBIO_POR_ADMINISTRADOR, SesionServicio } from '@nucleo';
import { Aviso, Boton, Campo } from '@ui';

/** Largo de la contraseña (SPEC-CORE-001). El servidor es la autoridad; aquí solo se avisa a tiempo. */
export const LARGO_MINIMO = 4;
export const LARGO_MAXIMO = 8;

/**
 * Cambio de contraseña obligatorio (IT-013, criterio 5; FR-CORE-005). Se muestra cuando la sesión
 * trae `debeCambiarContrasena` y bloquea el resto del cascarón. La ruta del servidor llega en 4p:
 * mientras la bandera `cambioContrasenaHabilitado` del entorno esté apagada, la pantalla solo
 * indica que el administrador debe cambiarla y deja cerrar la sesión. No inventa ningún contrato.
 */
@Component({
  selector: 'app-cambio-contrasena',
  imports: [Aviso, Boton, Campo],
  templateUrl: './cambio-contrasena.html',
  styleUrl: './cambio-contrasena.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CambioContrasena implements AfterViewInit {
  protected readonly sesion = inject(SesionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly documento = inject(DOCUMENT);

  protected readonly habilitado = inject(ENTORNO).cambioContrasenaHabilitado === true;
  protected readonly mensajeAdministrador = MENSAJE_CAMBIO_POR_ADMINISTRADOR;
  protected readonly minimo = LARGO_MINIMO;
  protected readonly maximo = LARGO_MAXIMO;

  protected readonly nueva = signal('');
  protected readonly repetida = signal('');
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorNueva = signal<string | null>(null);
  protected readonly errorRepetida = signal<string | null>(null);

  ngAfterViewInit(): void {
    // Primer control de la tarjeta: el campo nuevo, o «Cerrar sesión» si no hay cambio posible.
    const primero = this.anfitrion.nativeElement.querySelector<HTMLElement>('input, button');
    (primero ?? this.documento.body).focus();
  }

  protected async cambiar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando() || !this.habilitado) return;
    this.error.set(null);
    const largo = this.nueva().length;
    this.errorNueva.set(
      largo < LARGO_MINIMO || largo > LARGO_MAXIMO
        ? `La contraseña debe tener de ${LARGO_MINIMO} a ${LARGO_MAXIMO} caracteres.`
        : null,
    );
    this.errorRepetida.set(
      this.repetida() === this.nueva() ? null : 'Las dos contraseñas deben ser iguales.',
    );
    if (this.errorNueva() || this.errorRepetida()) return;

    this.enviando.set(true);
    const r = await this.sesion.cambiarContrasena(this.nueva());
    this.enviando.set(false);
    this.nueva.set('');
    this.repetida.set('');
    if (!r.correcto) this.error.set(r.mensaje);
  }
}
