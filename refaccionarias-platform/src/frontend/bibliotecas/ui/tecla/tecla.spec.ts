import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { Tecla } from './tecla';

@Component({
  imports: [Tecla],
  template: `<kbd uiTecla>F9</kbd>`,
})
class Anfitrion {}

describe('Tecla (IT-002, criterio 6; diseno-interfaz.md §4)', () => {
  it('es un elemento kbd nativo que muestra la tecla, y axe no marca violaciones', async () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    const el: HTMLElement = f.nativeElement.querySelector('kbd');
    expect(el.tagName).toBe('KBD');
    expect(el.textContent?.trim()).toBe('F9');
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });
});
