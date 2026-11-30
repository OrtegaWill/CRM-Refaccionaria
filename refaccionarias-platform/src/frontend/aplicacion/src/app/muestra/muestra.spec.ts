import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { Muestra } from './muestra';

describe('Muestra del Design System (IT-002, T5)', () => {
  it('muestra cada componente y axe no marca violaciones', async () => {
    const f = TestBed.createComponent(Muestra);
    f.detectChanges();
    const el: HTMLElement = f.nativeElement;
    expect(el.querySelectorAll('button[uiBoton]').length).toBeGreaterThanOrEqual(10);
    expect(el.querySelectorAll('ui-campo')).toHaveLength(5);
    expect(el.querySelectorAll('ui-insignia')).toHaveLength(5);
    expect(el.querySelectorAll('ui-aviso')).toHaveLength(4);
    expect(el.querySelectorAll('kbd[uiTecla]').length).toBeGreaterThanOrEqual(4);
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
