import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { textoDeEstilos } from '../pruebas/estilos';
import { Esqueleto, TipoEsqueleto } from './esqueleto';

@Component({
  imports: [Esqueleto],
  template: `<ui-esqueleto [tipo]="tipo" [cantidad]="cantidad" [altoFila]="alto" />`,
})
class Anfitrion {
  tipo: TipoEsqueleto = 'lineas';
  cantidad = 3;
  alto = 56;
}

function montar(ajuste: (a: Anfitrion) => void = () => undefined) {
  const f = TestBed.createComponent(Anfitrion);
  ajuste(f.componentInstance);
  f.detectChanges();
  const el: HTMLElement = f.nativeElement.querySelector('ui-esqueleto');
  return { f, el };
}

describe('Esqueleto (IT-006 T2; diseno-interfaz.md §4)', () => {
  it('líneas: dibuja la cantidad pedida de barras decorativas y anuncia «Cargando»', async () => {
    const { f, el } = montar((a) => (a.cantidad = 4));
    expect(el.getAttribute('data-tipo')).toBe('lineas');
    expect(el.getAttribute('role')).toBe('status');
    expect(el.getAttribute('aria-busy')).toBe('true');
    expect(el.textContent).toContain('Cargando');
    const barras = el.querySelectorAll('.barra');
    expect(barras).toHaveLength(4);
    barras.forEach((b) => expect(b.getAttribute('aria-hidden')).toBe('true'));
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('filas: cada fila mide lo pedido, dentro de 32 a 62 px', async () => {
    const { f, el } = montar((a) => {
      a.tipo = 'filas';
      a.cantidad = 5;
      a.alto = 60;
    });
    const barras = Array.from(el.querySelectorAll<HTMLElement>('.barra'));
    expect(barras).toHaveLength(5);
    barras.forEach((b) => expect(b.style.height).toBe('60px'));
    expect(await violacionesAxe(f.nativeElement)).toEqual([]);
  });

  it('el alto de fila se ajusta al rango del Design System', () => {
    const bajo = montar((a) => {
      a.tipo = 'filas';
      a.alto = 20;
    });
    expect(bajo.el.querySelector<HTMLElement>('.barra')!.style.height).toBe('32px');
    const alto = montar((a) => {
      a.tipo = 'filas';
      a.alto = 200;
    });
    expect(alto.el.querySelector<HTMLElement>('.barra')!.style.height).toBe('62px');
  });

  it('con «reducir movimiento» no anima', () => {
    montar();
    expect(textoDeEstilos()).toMatch(
      /prefers-reduced-motion:\s*reduce\)\s*\{[^@]*animation:\s*none/,
    );
  });

  it('no queda vacío aunque se pida cero', () => {
    const { el } = montar((a) => (a.cantidad = 0));
    expect(el.querySelectorAll('.barra')).toHaveLength(1);
  });
});
