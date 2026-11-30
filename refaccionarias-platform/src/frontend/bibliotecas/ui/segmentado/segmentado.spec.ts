import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { OpcionSegmentada, Segmentado } from './segmentado';

@Component({
  imports: [Segmentado],
  template: `<ui-segmentado etiqueta="Vista" [opciones]="opciones" [(valor)]="valor" />`,
})
class Anfitrion {
  opciones: OpcionSegmentada[] = [
    { valor: 'lista', etiqueta: 'Lista' },
    { valor: 'tarjetas', etiqueta: 'Tarjetas' },
    { valor: 'mapa', etiqueta: 'Mapa' },
  ];
  valor: string | null = 'lista';
}

function montar(ajuste: (a: Anfitrion) => void = () => undefined) {
  const f = TestBed.createComponent(Anfitrion);
  ajuste(f.componentInstance);
  f.detectChanges();
  const el: HTMLElement = f.nativeElement;
  const radios = () => Array.from(el.querySelectorAll<HTMLButtonElement>('[role="radio"]'));
  const tecla = (indice: number, key: string) => {
    radios()[indice].focus();
    radios()[indice].dispatchEvent(
      new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }),
    );
    f.detectChanges();
  };
  return { f, el, radios, tecla, a: f.componentInstance };
}

describe('Segmentado (IT-010, criterios 3 y 4; diseno-interfaz.md §4 y §9)', () => {
  it('es un radiogroup con nombre y una opción por radio, con axe sin violaciones', async () => {
    const { el, radios } = montar();
    const grupo = el.querySelector('ui-segmentado') as HTMLElement;
    expect(grupo.getAttribute('role')).toBe('radiogroup');
    expect(grupo.getAttribute('aria-label')).toBe('Vista');
    expect(radios().map((r) => r.getAttribute('aria-checked'))).toEqual(['true', 'false', 'false']);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  for (const n of [2, 4]) {
    it(`admite ${n} opciones`, async () => {
      const { el, radios } = montar(
        (a) =>
          (a.opciones = a.opciones
            .slice(0, 3)
            .concat(n === 4 ? [{ valor: 'x', etiqueta: 'Otra' }] : [])
            .slice(0, n)),
      );
      expect(radios()).toHaveLength(n);
      expect(await violacionesAxe(el)).toEqual([]);
    });
  }

  it('con una o con cinco opciones lanza un error en desarrollo', () => {
    for (const n of [1, 5]) {
      expect(() =>
        montar(
          (a) =>
            (a.opciones = Array.from({ length: n }, (_, i) => ({
              valor: `v${i}`,
              etiqueta: `V${i}`,
            }))),
        ),
      ).toThrow(/2 a 4 opciones/);
    }
  });

  it('una sola parada de Tab: solo la opción elegida tiene tabindex 0 (criterio 4)', () => {
    const { radios } = montar((a) => (a.valor = 'tarjetas'));
    expect(radios().map((r) => r.tabIndex)).toEqual([-1, 0, -1]);
  });

  it('sin valor elegido, la primera opción habilitada recibe Tab', () => {
    const { radios } = montar((a) => {
      a.valor = null;
      a.opciones[0] = { ...a.opciones[0], deshabilitada: true };
    });
    expect(radios().map((r) => r.tabIndex)).toEqual([-1, 0, -1]);
  });

  it('clic elige la opción', () => {
    const { f, radios, a } = montar();
    radios()[2].click();
    f.detectChanges();
    expect(a.valor).toBe('mapa');
    expect(radios().map((r) => r.tabIndex)).toEqual([-1, -1, 0]);
  });

  it('Flecha derecha y Flecha abajo mueven y eligen la siguiente', () => {
    const { tecla, a, radios } = montar();
    tecla(0, 'ArrowRight');
    expect(a.valor).toBe('tarjetas');
    expect(document.activeElement).toBe(radios()[1]);
    tecla(1, 'ArrowDown');
    expect(a.valor).toBe('mapa');
  });

  it('Flecha izquierda y Flecha arriba mueven y eligen la anterior', () => {
    const { tecla, a } = montar((x) => (x.valor = 'mapa'));
    tecla(2, 'ArrowLeft');
    expect(a.valor).toBe('tarjetas');
    tecla(1, 'ArrowUp');
    expect(a.valor).toBe('lista');
  });

  it('da la vuelta en los extremos', () => {
    const { tecla, a } = montar();
    tecla(0, 'ArrowLeft');
    expect(a.valor).toBe('mapa');
    tecla(2, 'ArrowRight');
    expect(a.valor).toBe('lista');
  });

  it('Inicio y Fin van a la primera y a la última', () => {
    const { tecla, a } = montar((x) => (x.valor = 'tarjetas'));
    tecla(1, 'End');
    expect(a.valor).toBe('mapa');
    tecla(2, 'Home');
    expect(a.valor).toBe('lista');
  });

  it('Espacio elige la opción con foco', () => {
    const { tecla, a } = montar();
    tecla(1, ' ');
    expect(a.valor).toBe('tarjetas');
  });

  it('salta las opciones deshabilitadas', () => {
    const { tecla, a } = montar((x) => (x.opciones[1] = { ...x.opciones[1], deshabilitada: true }));
    tecla(0, 'ArrowRight');
    expect(a.valor).toBe('mapa');
    tecla(2, 'ArrowLeft');
    expect(a.valor).toBe('lista');
  });

  it('una opción deshabilitada no se elige y axe sin violaciones', async () => {
    const { f, el, radios, a } = montar(
      (x) => (x.opciones[1] = { ...x.opciones[1], deshabilitada: true }),
    );
    radios()[1].click();
    f.detectChanges();
    expect(a.valor).toBe('lista');
    expect(radios()[1].disabled).toBe(true);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('otras teclas no cambian nada', () => {
    const { tecla, a } = montar();
    tecla(0, 'a');
    tecla(0, 'Enter');
    expect(a.valor).toBe('lista');
  });
});
