import { DOCUMENT } from '@angular/common';
import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  signal,
} from '@angular/core';
import { SesionServicio } from '@nucleo';
import { Aviso, Boton, Campo } from '@ui';

/** Largo de la contraseña (SPEC-CORE-001). El servidor es la autoridad; aquí solo se avisa a tiempo. */
export const LARGO_MINIMO = 4;
export const LARGO_MAXIMO = 8;

/**
 * Cambio de contraseña obligatorio (IT-013, criterio 5; FR-CORE-005). Se muestra cuando la sesión
 * trae `debeCambiarContrasena` y bloquea el resto del cascarón. Llama a
 * `POST /core/sesiones/contrasena` (IT-011; IT-014, criterio 6): con 204 el cascarón queda libre; con
 * 422 muestra el mensaje de su código. La longitud de 4 a 8 se valida aquí solo para avisar a
 * tiempo: el servidor es la autoridad.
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

  protected readonly minimo = LARGO_MINIMO;
  protected readonly maximo = LARGO_MAXIMO;

  protected readonly actual = signal('');
  protected readonly nueva = signal('');
  protected readonly repetida = signal('');
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorActual = signal<string | null>(null);
  protected readonly errorNueva = signal<string | null>(null);
  protected readonly errorRepetida = signal<string | null>(null);

  ngAfterViewInit(): void {
    // Primer control de la tarjeta: la contraseña actual.
    const primero = this.anfitrion.nativeElement.querySelector<HTMLElement>('input, button');
    (primero ?? this.documento.body).focus();
  }

  protected async cambiar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando()) return;
    this.error.set(null);
    this.errorActual.set(this.actual() ? null : 'Escribe tu contraseña actual.');
    const largo = this.nueva().length;
    this.errorNueva.set(
      largo < LARGO_MINIMO || largo > LARGO_MAXIMO
        ? `La contraseña debe tener de ${LARGO_MINIMO} a ${LARGO_MAXIMO} caracteres.`
        : null,
    );
    this.errorRepetida.set(
      this.repetida() === this.nueva() ? null : 'Las dos contraseñas deben ser iguales.',
    );
    if (this.errorActual() || this.errorNueva() || this.errorRepetida()) return;

    this.enviando.set(true);
    const r = await this.sesion.cambiarContrasena(this.actual(), this.nueva());
    this.enviando.set(false);
    // Ninguna contraseña se conserva en pantalla, haya salido bien o mal.
    this.actual.set('');
    this.nueva.set('');
    this.repetida.set('');
    if (!r.correcto) this.error.set(r.mensaje);
  }
}
