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
describe('«Ver 50 filas» por omisión (diseño 2026-12, regla de Will)', () => {
  it('arranca encendido: 50 filas, sin ajustar la tarjeta', () => {
    const s = TestBed.inject(FilasServicio);
    expect(s.ver50()).toBe(true);
    expect(s.ajustar()).toBe(false);
    expect(s.tamano()).toBe(FILAS_EN_PAGINA);
  });
});

describe('Ajuste de filas (IT-485; DEC-255)', () => {
  // Estas pruebas parten del interruptor apagado para probar el ajuste.
  beforeEach(() => TestBed.inject(FilasServicio).ver50.set(false));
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

  describe('IT-721: el aviso que cambia el alto no repite la consulta', () => {
    let devoluciones: (() => void)[];
    let originalRO: unknown;
    let altoVentana: PropertyDescriptor | undefined;
    beforeEach(() => {
      devoluciones = [];
      originalRO = (globalThis as Record<string, unknown>)['ResizeObserver'];
      altoVentana = Object.getOwnPropertyDescriptor(window, 'innerHeight');
      (globalThis as Record<string, unknown>)['ResizeObserver'] = class {
        constructor(cb: () => void) {
          devoluciones.push(cb);
        }
        observe(): void {
          /* sin efecto */
        }
        disconnect(): void {
          /* sin efecto */
        }
      };
    });
    afterEach(() => {
      (globalThis as Record<string, unknown>)['ResizeObserver'] = originalRO;
      if (altoVentana) Object.defineProperty(window, 'innerHeight', altoVentana);
    });

    it('IT-721 criterio 3: un cambio de alto del contenedor sin cambio de ventana no recalcula; con ventana distinta, sí', async () => {
      Object.defineProperty(window, 'innerHeight', { configurable: true, value: 800 });
      const f = TestBed.createComponent(Anfitrion);
      f.detectChanges();
      await f.whenStable();
      const caja = (f.nativeElement as HTMLElement).querySelector('.caja') as HTMLElement;
      let altoCaja = alto(13);
      Object.defineProperty(caja, 'clientHeight', { configurable: true, get: () => altoCaja });
      const avisar = () => devoluciones[devoluciones.length - 1]();
      avisar(); // primera medición
      f.detectChanges();
      await f.whenStable();
      altoCaja = alto(9); // aparece el aviso
      avisar();
      altoCaja = alto(13); // desaparece
      avisar();
      altoCaja = alto(9);
      avisar();
      f.detectChanges();
      await f.whenStable();
      expect(TestBed.inject(FilasServicio).tamano()).toBe(13);
      expect(f.componentInstance.recargas().length).toBeLessThanOrEqual(1);
      Object.defineProperty(window, 'innerHeight', { configurable: true, value: 600 });
      avisar();
      f.detectChanges();
      await f.whenStable();
      expect(TestBed.inject(FilasServicio).tamano()).toBe(9);
    });

    it('IT-721: un primer aviso con alto 0 no fija la ventana; el siguiente con alto real sí mide', async () => {
      Object.defineProperty(window, 'innerHeight', { configurable: true, value: 800 });
      const f = TestBed.createComponent(Anfitrion);
      f.detectChanges();
      await f.whenStable();
      const caja = (f.nativeElement as HTMLElement).querySelector('.caja') as HTMLElement;
      let altoCaja = 0;
      Object.defineProperty(caja, 'clientHeight', { configurable: true, get: () => altoCaja });
      devoluciones[devoluciones.length - 1]();
      altoCaja = alto(7);
      devoluciones[devoluciones.length - 1]();
      expect(TestBed.inject(FilasServicio).tamano()).toBe(7);
    });
  });
});
