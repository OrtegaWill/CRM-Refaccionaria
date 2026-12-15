import { ElementRef } from '@angular/core';

/**
 * IT-669: tras un envío fallido, el foco va al primer campo marcado `aria-invalid`.
 * Se difiere un turno para que el campo ya muestre su error.
 */
export function enfocarPrimerError(anfitrion: ElementRef<HTMLElement>): void {
  setTimeout(() =>
    anfitrion.nativeElement
      .querySelector<HTMLElement>('input[aria-invalid="true"], select[aria-invalid="true"]')
      ?.focus(),
  );
}
