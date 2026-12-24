import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, RouterLink } from '@angular/router';
import { violacionesAxe } from '../pruebas/axe';
import { textoDeEstilos } from '../pruebas/estilos';
import { TarjetaIndicador } from './indicador';
import { FranjaIndicadores } from './indicadores';

@Component({
  imports: [FranjaIndicadores, RouterLink, TarjetaIndicador],
  template: `
    <ui-indicadores etiqueta="Indicadores de prueba" data-franja>
      <ui-indicador titulo="Cobrado hoy" cifra="$1,200.00" nota="3 cobros" [acento]="true" data-a />
      <ui-indicador titulo="Total"><span data-proyectada>42</span></ui-indicador>
      <a ui-indicador titulo="Pendientes" nota="" routerLink="/destino" data-enlace>2</a>
    </ui-indicadores>
  `,
})
class Anfitrion {}

describe('ui-indicador y ui-indicadores (IT-837, DEC-317; diseno-interfaz.md §4)', () => {
  function montar() {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    const el: HTMLElement = f.nativeElement;
    return { f, el, q: (s: string) => el.querySelector(s) as HTMLElement };
  }

  it('la franja es una región con su nombre y cada indicador lleva título, cifra y nota; axe sin violaciones', async () => {
    const { el, q } = montar();
    const region = q('[data-franja] section');
    expect(region.getAttribute('aria-label')).toBe('Indicadores de prueba');
    expect(region.querySelectorAll('.indicador')).toHaveLength(3);
    expect(q('[data-a] .titulo').textContent).toBe('Vendido hoy');
    expect(q('[data-a] .cifra').textContent).toBe('$1,200.00');
    expect(q('[data-a] .nota').textContent).toBe('3 cobros');
    expect(q('[data-a]').classList).toContain('acento');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('la cifra puede llegar proyectada; sin nota no se pinta, y una nota vacía sí (como antes)', () => {
    const { el, q } = montar();
    const proyectada = el.querySelectorAll('ui-indicador')[1] as HTMLElement;
    expect(proyectada.querySelector('.cifra [data-proyectada]')?.textContent).toBe('42');
    expect(proyectada.querySelector('.nota')).toBeNull();
    expect(proyectada.classList).not.toContain('acento');
    expect(q('[data-enlace] .nota')).not.toBeNull();
  });

  it('como enlace es un <a> que lleva a su ruta', () => {
    const { q } = montar();
    const a = q('[data-enlace]');
    expect(a.tagName).toBe('A');
    expect(a.getAttribute('href')).toBe('/destino');
    expect(a.classList).toContain('indicador');
  });

  it('los estilos solo leen tokens: ni hex ni rgb fuera de tokens.css', () => {
    montar();
    const css = textoDeEstilos();
    expect(css).toContain('--primary-text');
    const propios = css
      .split('}')
      .filter((r) => /\.cifra|\.indicadores|indicador/.test(r))
      .join('}');
    expect(propios).not.toMatch(/#[0-9a-f]{3,8}\b|rgba?\(/i);
  });
});
