import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { FirmaEnPantalla } from './firma-pantalla';

@Component({
  imports: [FirmaEnPantalla],
  template: `<button data-disparador (click)="abierta = true">Firmar</button>
    @if (abierta) {
      <app-taller-firma (cancelar)="abierta = false" />
    }`,
})
class Anfitrion {
  abierta = false;
}

describe('Firma en pantalla: diálogo accesible (IT-670)', () => {
  it('Esc cierra, el foco inicial va al lienzo y vuelve al disparador; sin violaciones axe', async () => {
    const f = TestBed.createComponent(Anfitrion);
    document.body.appendChild(f.nativeElement);
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    const disparador = el.querySelector<HTMLButtonElement>('[data-disparador]')!;
    disparador.focus();
    disparador.click();
    f.detectChanges();
    await new Promise((r) => setTimeout(r, 10));
    const dialogo = el.querySelector('[role="dialog"]')!;
    expect(dialogo.getAttribute('aria-label')).toBe('Firma del cliente');
    expect(document.activeElement).toBe(el.querySelector('[data-lienzo]'));
    expect(await violacionesAxe(el)).toEqual([]);
    dialogo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    f.detectChanges();
    expect(el.querySelector('[role="dialog"]')).toBeNull();
    expect(document.activeElement).toBe(disparador);
    f.nativeElement.remove();
  });
});
