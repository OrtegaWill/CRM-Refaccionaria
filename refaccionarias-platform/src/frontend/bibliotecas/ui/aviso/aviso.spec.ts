import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { Aviso, TonoAviso } from './aviso';

@Component({
  imports: [Aviso],
  template: `<ui-aviso [tono]="tono" [titulo]="titulo"
    >Revisa el dato y vuelve a intentar.</ui-aviso
  >`,
})
class Anfitrion {
  tono: TonoAviso = 'informacion';
  titulo: string | null = null;
}

describe('Aviso (IT-002, criterio 6; diseno-interfaz.md §4 y §9)', () => {
  for (const tono of ['correcto', 'advertencia', 'peligro', 'informacion'] as TonoAviso[]) {
    it(`tono ${tono}: lleva icono decorativo y texto, tiene el rol correcto y axe no marca violaciones`, async () => {
      const f = TestBed.createComponent(Anfitrion);
      f.componentInstance.tono = tono;
      f.componentInstance.titulo = 'Atención';
      f.detectChanges();
      const el: HTMLElement = f.nativeElement.querySelector('ui-aviso');
      expect(el.getAttribute('data-tono')).toBe(tono);
      // Los errores que bloquean van en role="alert"; el resto en una región de estado (§9).
      expect(el.getAttribute('role')).toBe(tono === 'peligro' ? 'alert' : 'status');
      expect(el.querySelector('svg')?.getAttribute('aria-hidden')).toBe('true');
      expect(el.textContent).toContain('Atención');
      expect(el.textContent).toContain('Revisa el dato y vuelve a intentar.');
      expect(await violacionesAxe(f.nativeElement)).toEqual([]);
    });
  }

  it('sin título solo muestra el mensaje', () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    expect(f.nativeElement.querySelector('.titulo')).toBeNull();
  });
});
