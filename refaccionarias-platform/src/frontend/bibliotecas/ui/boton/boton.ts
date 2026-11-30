import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  input,
  isDevMode,
} from '@angular/core';
import { LucideDynamicIcon, LucideIconInput } from '@lucide/angular';

export type VarianteBoton = 'primario' | 'secundario' | 'fantasma' | 'destructivo';
export type TamanoBoton = 'compacto' | 'normal' | 'tactil' | 'principal';

/**
 * Botón del Design System (diseno-interfaz.md §4). Se usa sobre un `<button>` nativo:
 * `<button uiBoton variante="primario">Guardar</button>`.
 *
 * Un solo primario por zona. Con icono y texto el icono acompaña al texto; si el botón solo lleva
 * icono hay que declararlo con `soloIcono` y dar `aria-label` (o `aria-labelledby`): en desarrollo
 * el componente lanza un error si falta.
 */
@Component({
  selector: 'button[uiBoton]',
  imports: [LucideDynamicIcon],
  templateUrl: './boton.html',
  styleUrl: './boton.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[attr.data-variante]': 'variante()',
    '[attr.data-tamano]': 'tamano()',
    '[attr.data-solo-icono]': 'soloIcono() ? "" : null',
  },
})
export class Boton implements AfterViewInit {
  readonly variante = input<VarianteBoton>('secundario');
  readonly tamano = input<TamanoBoton>('normal');
  readonly icono = input<LucideIconInput | null>(null);
  /** El botón no tiene texto visible: exige nombre accesible (diseno-interfaz.md §4). */
  readonly soloIcono = input(false);

  private readonly anfitrion = inject<ElementRef<HTMLButtonElement>>(ElementRef);

  ngAfterViewInit(): void {
    const el = this.anfitrion.nativeElement;
    const nombre =
      el.getAttribute('aria-label')?.trim() || el.getAttribute('aria-labelledby')?.trim();
    if (isDevMode() && this.soloIcono() && !nombre) {
      throw new Error('Un botón que solo lleva icono exige aria-label (diseno-interfaz.md §4).');
    }
  }
}
