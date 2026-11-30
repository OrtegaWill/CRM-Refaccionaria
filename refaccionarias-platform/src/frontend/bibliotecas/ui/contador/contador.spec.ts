import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { textoDeEstilos } from '../pruebas/estilos';
import { Contador, TamanoContador } from './contador';

@Component({
  imports: [Contador],
  template: `
    <ui-contador
      etiqueta="Cantidad"
      [tamano]="tamano"
      [minimo]="minimo"
      [maximo]="maximo"
      [paso]="paso"
      [deshabilitado]="deshabilitado"
      [(valor)]="valor"
    />
  `,
})
class Anfitrion {
  tamano: TamanoContador = 'tactil';
  minimo = 0;
  maximo: number | null = null;
  paso = 1;
  deshabilitado = false;
  valor = 3;
}

function montar(ajuste: (a: Anfitrion) => void = () => undefined) {
  const f = TestBed.createComponent(Anfitrion);
  ajuste(f.componentInstance);
  f.detectChanges();
  const el: HTMLElement = f.nativeElement;
  const [menos, mas] = Array.from(el.querySelectorAll<HTMLButtonElement>('button'));
  const input = el.querySelector('input') as HTMLInputElement;
  const escribir = (texto: string) => {
    input.value = texto;
    input.dispatchEvent(new Event('change'));
    f.detectChanges();
  };
  const mensaje = () => el.querySelector('.mensaje')?.textContent?.trim() ?? '';
  return { f, el, menos, mas, input, escribir, mensaje, a: f.componentInstance };
}

describe('Contador (IT-010 T-contador, criterios 3 y 5; diseno-interfaz.md §4)', () => {
  for (const tamano of ['tactil', 'compacto'] as TamanoContador[]) {
    it(`tamaño ${tamano}: se marca, tiene nombre accesible y axe sin violaciones`, async () => {
      const { f, el, menos, mas, input } = montar((a) => (a.tamano = tamano));
      expect(el.querySelector('ui-contador')?.getAttribute('data-tamano')).toBe(tamano);
      expect(input.getAttribute('aria-label')).toBe('Cantidad');
      expect(menos.getAttribute('aria-label')).toBe('Disminuir cantidad');
      expect(mas.getAttribute('aria-label')).toBe('Aumentar cantidad');
      expect(input.type).toBe('number');
      expect(el.querySelectorAll('svg[aria-hidden="true"]')).toHaveLength(2);
      expect(await violacionesAxe(el)).toEqual([]);
      void f;
    });
  }

  it('los altos de 44 y 28 px salen de --control-touch y --control-sm', () => {
    montar();
    const css = textoDeEstilos();
    expect(css).toMatch(/height:\s*var\(--control-touch\)/);
    expect(css).toMatch(/height:\s*var\(--control-sm\)/);
  });

  it('+ y − cambian el valor en un paso y lo reflejan en el campo (CP-contador)', () => {
    const { f, menos, mas, input, a } = montar();
    mas.click();
    f.detectChanges();
    expect(a.valor).toBe(4);
    expect(input.value).toBe('4');
    menos.click();
    menos.click();
    f.detectChanges();
    expect(a.valor).toBe(2);
  });

  it('respeta el paso, incluso decimal, sin error de punto flotante', () => {
    const { f, mas, a } = montar((x) => {
      x.paso = 0.1;
      x.valor = 0.2;
    });
    mas.click();
    f.detectChanges();
    expect(a.valor).toBe(0.3);
    const m = montar((x) => {
      x.paso = 5;
      x.valor = 10;
    });
    m.mas.click();
    expect(m.a.valor).toBe(15);
    expect(f).toBeTruthy();
  });

  it('− también respeta un paso distinto de 1', () => {
    const { f, menos, a } = montar((x) => {
      x.paso = 5;
      x.valor = 12;
    });
    menos.click();
    f.detectChanges();
    expect(a.valor).toBe(7);
  });

  it('un paso que rebasaría el mínimo se queda en el mínimo', () => {
    const { f, menos, a } = montar((x) => {
      x.paso = 2;
      x.valor = 1;
    });
    menos.click();
    f.detectChanges();
    expect(a.valor).toBe(0);
  });

  it('respeta el mínimo: − se deshabilita en el límite y no baja de ahí', () => {
    const { f, menos, a } = montar((x) => {
      x.minimo = 1;
      x.valor = 2;
    });
    menos.click();
    f.detectChanges();
    expect(a.valor).toBe(1);
    expect(menos.disabled).toBe(true);
    menos.click();
    expect(a.valor).toBe(1);
  });

  it('respeta el máximo: + se deshabilita en el límite y no sube de ahí', () => {
    const { f, mas, input, a } = montar((x) => {
      x.maximo = 4;
      x.valor = 3;
    });
    expect(input.getAttribute('max')).toBe('4');
    mas.click();
    f.detectChanges();
    expect(a.valor).toBe(4);
    expect(mas.disabled).toBe(true);
  });

  it('un paso que rebasaría el máximo se queda en el máximo', () => {
    const { f, mas, a } = montar((x) => {
      x.maximo = 4;
      x.paso = 5;
      x.valor = 3;
    });
    mas.click();
    f.detectChanges();
    expect(a.valor).toBe(4);
  });

  it('sin máximo, + nunca se deshabilita', () => {
    const { input, mas } = montar((x) => (x.valor = 9999));
    expect(input.hasAttribute('max')).toBe(false);
    expect(mas.disabled).toBe(false);
  });

  it('un valor escrito en rango se acepta sin mensaje', () => {
    const { escribir, a, mensaje } = montar();
    escribir('12');
    expect(a.valor).toBe(12);
    expect(mensaje()).toBe('');
  });

  it('un valor escrito por debajo del mínimo se corrige y dice qué pasó (criterio 5)', () => {
    const { escribir, a, input, mensaje } = montar((x) => (x.minimo = 1));
    escribir('-4');
    expect(a.valor).toBe(1);
    expect(input.value).toBe('1');
    expect(mensaje()).toBe('El mínimo es 1. Se ajustó a 1.');
  });

  it('un valor escrito por encima del máximo se corrige y dice qué pasó (criterio 5)', async () => {
    const { f, el, escribir, a, input, mensaje } = montar((x) => (x.maximo = 10));
    escribir('50');
    expect(a.valor).toBe(10);
    expect(input.value).toBe('10');
    expect(mensaje()).toBe('El máximo es 10. Se ajustó a 10.');
    expect(input.getAttribute('aria-describedby')).toBe(el.querySelector('.mensaje')?.id);
    expect(await violacionesAxe(el)).toEqual([]);
    void f;
  });

  it('un texto que no es número se rechaza, conserva el valor y lo dice', () => {
    const { escribir, a, input, mensaje } = montar();
    escribir('');
    expect(a.valor).toBe(3);
    expect(input.value).toBe('3');
    expect(mensaje()).toBe('Escribe un número válido. Se conservó 3.');
  });

  it('Enter confirma lo escrito', () => {
    const { f, input, a } = montar((x) => (x.maximo = 5));
    input.value = '9';
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    f.detectChanges();
    expect(a.valor).toBe(5);
  });

  it('usar + o − borra el mensaje anterior', () => {
    const { f, escribir, menos, mensaje } = montar((x) => (x.maximo = 5));
    escribir('9');
    expect(mensaje()).not.toBe('');
    menos.click();
    f.detectChanges();
    expect(mensaje()).toBe('');
  });

  it('deshabilitado: ni campo ni botones responden, y axe sin violaciones', async () => {
    const { el, menos, mas, input } = montar((x) => (x.deshabilitado = true));
    expect([menos.disabled, mas.disabled, input.disabled]).toEqual([true, true, true]);
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
