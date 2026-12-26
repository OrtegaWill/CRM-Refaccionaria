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

  // IT-878 (DEC-317): los iconos van como datos; el SVG y sus clases son los mismos que con los componentes de Lucide.
  const ESPERADOS: Record<TonoAviso, { clases: string[]; trazos: number }> = {
    correcto: { clases: ['lucide', 'lucide-circle-check', 'lucide-check-circle-2'], trazos: 2 },
    advertencia: {
      clases: [
        'lucide',
        'lucide-triangle-exclamation-point',
        'lucide-alert-triangle',
        'lucide-triangle-alert',
      ],
      trazos: 3,
    },
    peligro: {
      clases: [
        'lucide',
        'lucide-octagon-exclamation-point',
        'lucide-alert-octagon',
        'lucide-octagon-alert',
      ],
      trazos: 3,
    },
    informacion: { clases: ['lucide', 'lucide-info'], trazos: 3 },
  };
  for (const [tono, esperado] of Object.entries(ESPERADOS) as [
    TonoAviso,
    (typeof ESPERADOS)[TonoAviso],
  ][]) {
    it(`tono ${tono}: dibuja su icono de Lucide con las mismas clases (IT-878)`, () => {
      const f = TestBed.createComponent(Anfitrion);
      f.componentInstance.tono = tono;
      f.detectChanges();
      const svg = f.nativeElement.querySelector('ui-aviso svg') as SVGElement;
      expect([...svg.classList].sort()).toEqual([...esperado.clases].sort());
      expect(svg.querySelectorAll('path, circle').length).toBe(esperado.trazos);
      expect(svg.getAttribute('viewBox')).toBe('0 0 24 24');
    });
  }

  it('sin título solo muestra el mensaje', () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    expect(f.nativeElement.querySelector('.titulo')).toBeNull();
  });
});
