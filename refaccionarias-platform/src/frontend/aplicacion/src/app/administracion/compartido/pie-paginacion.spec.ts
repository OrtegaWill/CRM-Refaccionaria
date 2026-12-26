import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { PiePaginacion } from './pie-paginacion';

@Component({
  imports: [PiePaginacion],
  template: `<app-pie-paginacion
    [pagina]="pagina()"
    [total]="120"
    [tamano]="50"
    (ir)="idas.push($event)"
  />`,
})
class Anfitrion {
  readonly pagina = signal(1);
  readonly idas: number[] = [];
}

/** Pie de paginación (diseño 2026-12, regla de Will): Primero, Anterior, Siguiente y Último, compactos. */
describe('PiePaginacion', () => {
  it('Primero y Último van a la primera y a la última página, y se apagan en los extremos', () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    const b = (d: string) => el.querySelector(`[data-${d}]`) as HTMLButtonElement;
    expect(el.querySelector('[data-resumen]')?.textContent).toContain('Página 1 de 3');
    expect(b('primero').disabled).toBe(true);
    expect(b('anterior').disabled).toBe(true);
    b('ultimo').click();
    f.componentInstance.pagina.set(3);
    f.detectChanges();
    expect(b('ultimo').disabled).toBe(true);
    expect(b('siguiente').disabled).toBe(true);
    b('primero').click();
    expect(f.componentInstance.idas).toEqual([3, 1]);
  });
});
