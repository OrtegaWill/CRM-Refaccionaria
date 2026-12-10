import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import {
  AjusteFilas,
  FILAS_EN_PAGINA,
  FilasServicio,
  InterruptorFilas,
  recargarAlCambiarTamano,
} from './ajuste-filas';

@Component({
  imports: [AjusteFilas, InterruptorFilas],
  template: `<ui-interruptor-filas />
    <div uiAjusteFilas class="caja"></div>`,
})
class Anfitrion {
  readonly recargas = signal<number[]>([]);
  constructor() {
    const filas = TestBed.inject(FilasServicio);
    recargarAlCambiarTamano(() => this.recargas.update((r) => [...r, filas.tamano()]));
  }
}

/** IT-485, DEC-255: mecanismo compartido de «Ver 50 filas» (cálculo de filas, interruptor y recarga). */
describe('Ajuste de filas (IT-485; DEC-255)', () => {
  const alto = (filas: number, sobrante = 0) => 38 + filas * 36 + sobrante;

  it('sin ResizeObserver arranca en 50 filas', () => {
    expect(typeof ResizeObserver).toBe('undefined');
    expect(TestBed.inject(FilasServicio).tamano()).toBe(FILAS_EN_PAGINA);
  });

  it('apagado: las filas que caben son floor((alto - 38) / 36), entre 1 y 50', () => {
    const s = TestBed.inject(FilasServicio);
    s.ajustarA(alto(13, 35));
    expect(s.tamano()).toBe(13);
    s.ajustarA(alto(13) - 1);
    expect(s.tamano()).toBe(12);
    s.ajustarA(alto(0, 5));
    expect(s.tamano()).toBe(1);
    s.ajustarA(alto(90));
    expect(s.tamano()).toBe(50);
    s.ajustarA(0);
    expect(s.tamano()).toBe(50);
  });

  it('encendido: 50 filas y la tarjeta ya no se ajusta', () => {
    const s = TestBed.inject(FilasServicio);
    s.ajustarA(alto(9));
    expect(s.ajustar()).toBe(true);
    s.ver50.set(true);
    expect(s.tamano()).toBe(50);
    expect(s.ajustar()).toBe(false);
  });

  it('el interruptor cambia la preferencia, tiene texto «Ver 50 filas» a la izquierda y pasa axe', async () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    const entrada = el.querySelector('[data-ver-50]') as HTMLInputElement;
    expect(entrada.getAttribute('role')).toBe('switch');
    expect(entrada.previousElementSibling?.textContent).toBe('Ver 50 filas');
    expect(await violacionesAxe(el)).toEqual([]);
    entrada.click();
    expect(TestBed.inject(FilasServicio).ver50()).toBe(true);
  });

  it('recargarAlCambiarTamano avisa solo cuando el tamaño cambia, no al inicio ni con el mismo valor', async () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    const s = TestBed.inject(FilasServicio);
    await f.whenStable();
    expect(f.componentInstance.recargas()).toEqual([]);
    s.ajustarA(alto(13));
    f.detectChanges();
    await f.whenStable();
    s.ajustarA(alto(13, 10));
    f.detectChanges();
    await f.whenStable();
    s.ver50.set(true);
    f.detectChanges();
    await f.whenStable();
    expect(f.componentInstance.recargas()).toEqual([13, 50]);
  });
});
