import { InteractivityChecker } from '@angular/cdk/a11y';
import { NgComponentOutlet, NgTemplateOutlet } from '@angular/common';
import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  TemplateRef,
  ViewEncapsulation,
  inject,
  viewChild,
} from '@angular/core';
import { LucideX } from '@lucide/angular';
import { Boton } from '../boton/boton';
import { CONFIG_SUPERPOSICION } from './superposicion.tipos';

const CONTROLES =
  'a[href], button, input, select, textarea, [tabindex]:not([tabindex="-1"]), [contenteditable="true"]';

/**
 * Contenedor visual del panel lateral y del diálogo (uso interno del servicio): encabezado con el
 * título enlazado por `aria-labelledby`, botón de cerrar y cuerpo con el contenido. Al abrir pone
 * el foco en el primer control del cuerpo; si no hay, en el botón de cerrar.
 */
@Component({
  selector: 'ui-contenido-superposicion',
  imports: [Boton, NgComponentOutlet, NgTemplateOutlet],
  templateUrl: './contenido-superposicion.html',
  styleUrl: './contenido-superposicion.css',
  // Sin encapsulación: el fondo (`.ui-fondo`) vive fuera de este componente, en el overlay.
  encapsulation: ViewEncapsulation.None,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[attr.data-tipo]': 'config.tipo' },
})
export class ContenidoSuperposicion implements AfterViewInit {
  protected readonly config = inject(CONFIG_SUPERPOSICION);
  protected readonly iconoCerrar = LucideX;
  protected readonly esPlantilla = this.config.contenido instanceof TemplateRef;
  protected readonly plantilla = this.config.contenido as TemplateRef<unknown>;
  protected readonly componente = this.config.contenido as never;
  protected readonly contexto = { $implicit: this.config.datos, ref: this.config.ref };

  private readonly cuerpo = viewChild.required<ElementRef<HTMLElement>>('cuerpo');
  private readonly botonCerrar = viewChild.required('btnCerrar', {
    read: ElementRef<HTMLButtonElement>,
  });
  private readonly revisor = inject(InteractivityChecker);

  ngAfterViewInit(): void {
    const primero = Array.from(
      this.cuerpo().nativeElement.querySelectorAll<HTMLElement>(CONTROLES),
    ).find((el) => this.revisor.isTabbable(el));
    (primero ?? this.botonCerrar().nativeElement).focus();
  }

  protected cerrar(): void {
    void this.config.ref.intentarCerrar();
  }
}
