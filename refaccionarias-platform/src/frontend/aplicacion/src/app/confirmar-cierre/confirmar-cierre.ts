import { DOCUMENT } from '@angular/common';
import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  HostListener,
  inject,
  viewChild,
} from '@angular/core';
import { SesionServicio } from '@nucleo';
import { Boton } from '@ui';

/**
 * Confirmación de cierre de sesión con captura en curso (IT-013, criterio 4; DEC-088 a). Cubre la
 * aplicación como el bloqueo y deja el foco en «Seguir trabajando», la opción que no pierde nada.
 * Esc cancela. Cancelar devuelve el foco al control que lo tenía, sin tocar lo capturado.
 */
@Component({
  selector: 'app-confirmar-cierre',
  imports: [Boton],
  templateUrl: './confirmar-cierre.html',
  styleUrl: './confirmar-cierre.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConfirmarCierre implements AfterViewInit {
  protected readonly sesion = inject(SesionServicio);
  private readonly documento = inject(DOCUMENT);
  private readonly cancelar = viewChild.required('cancelar', { read: ElementRef });
  private readonly previo = this.documento.activeElement as HTMLElement | null;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      if (this.previo && this.documento.contains(this.previo)) this.previo.focus();
    });
  }

  ngAfterViewInit(): void {
    (this.cancelar().nativeElement as HTMLElement).focus();
  }

  @HostListener('document:keydown.escape')
  protected alEscape(): void {
    this.sesion.cancelarCierre();
  }
}
