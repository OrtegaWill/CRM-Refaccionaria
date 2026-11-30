import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { violacionesAxe } from '@ui/pruebas/axe';
import { TemaServicio } from '@nucleo';
import { Cascaron } from './cascaron';

function textoDeEstilos(): string {
  return Array.from(document.querySelectorAll('style'))
    .map((s) => s.textContent ?? '')
    .join('\n');
}

/** IT-002, criterio 9: medidas de estructura de los tokens y landmarks HTML correctos. */
describe('Cascaron (IT-002, T4, criterio 9)', () => {
  function montar() {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const f = TestBed.createComponent(Cascaron);
    f.detectChanges();
    return f;
  }

  it('tiene los landmarks header, nav, main y footer, uno de cada uno', () => {
    const el: HTMLElement = montar().nativeElement;
    for (const etiqueta of ['header', 'nav', 'main', 'footer']) {
      expect(el.querySelectorAll(etiqueta), etiqueta).toHaveLength(1);
    }
    expect(el.querySelector('nav')?.getAttribute('aria-label')).toBe('Navegación principal');
  });

  it('el área de trabajo contiene la salida de rutas y está vacía', () => {
    const main: HTMLElement = montar().nativeElement.querySelector('main');
    expect(main.querySelector('router-outlet')).not.toBeNull();
    expect(main.textContent?.trim()).toBe('');
  });

  it('usa las medidas de estructura de los tokens y ningún valor suelto', () => {
    montar();
    const css = textoDeEstilos();
    expect(css).toMatch(/height:\s*var\(--topbar-height\)/);
    expect(css).toMatch(/width:\s*var\(--rail-width\)/);
    expect(css).toMatch(/height:\s*var\(--statusbar-height\)/);
    expect(css).toMatch(/grid-template-columns:\s*var\(--rail-width\)/);
  });

  it('el botón de tema tiene nombre accesible y cambia el tema', () => {
    const f = montar();
    const boton: HTMLButtonElement = f.nativeElement.querySelector('header button');
    expect(boton.getAttribute('aria-label')).toBe('Cambiar a tema oscuro');
    boton.click();
    f.detectChanges();
    expect(TestBed.inject(TemaServicio).tema()).toBe('oscuro');
    expect(boton.getAttribute('aria-label')).toBe('Cambiar a tema claro');
    TestBed.inject(TemaServicio).establecer('claro');
  });

  it('axe no marca violaciones', async () => {
    const f = montar();
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });
});
