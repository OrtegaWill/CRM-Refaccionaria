import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { Insignia, TonoInsignia } from './insignia';

@Component({
  imports: [Insignia],
  template: `<ui-insignia [tono]="tono" texto="Disponible" />`,
})
class Anfitrion {
  tono: TonoInsignia = 'neutra';
}

describe('Insignia (IT-002, criterio 6; diseno-interfaz.md §4)', () => {
  for (const tono of [
    'correcto',
    'advertencia',
    'peligro',
    'informacion',
    'neutra',
  ] as TonoInsignia[]) {
    it(`tono ${tono}: siempre lleva texto, el punto es decorativo y axe no marca violaciones`, async () => {
      const f = TestBed.createComponent(Anfitrion);
      f.componentInstance.tono = tono;
      f.detectChanges();
      const el: HTMLElement = f.nativeElement.querySelector('ui-insignia');
      expect(el.getAttribute('data-tono')).toBe(tono);
      expect(el.textContent?.trim()).toBe('Disponible');
      expect(el.querySelector('.punto')?.getAttribute('aria-hidden')).toBe('true');
      expect(await violacionesAxe(f.nativeElement)).toEqual([]);
    });
  }
});
