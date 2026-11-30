import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Boton } from '../boton/boton';
import { violacionesAxe } from '../pruebas/axe';
import { EstadoVacio, VarianteEstadoVacio } from './estado-vacio';

@Component({
  imports: [EstadoVacio, Boton],
  template: `
    <ui-estado-vacio [variante]="variante" titulo="No hay nada aquí" [descripcion]="descripcion">
      <button uiBoton accion (click)="clics = clics + 1">Agregar el primero</button>
    </ui-estado-vacio>
  `,
})
class Anfitrion {
  variante: VarianteEstadoVacio = 'sin-datos';
  descripcion: string | null = 'Cuando agregues uno aparecerá en esta lista.';
  clics = 0;
}

@Component({
  imports: [EstadoVacio],
  template: `<ui-estado-vacio titulo="Sin acción" />`,
})
class AnfitrionSinAccion {}

describe('EstadoVacio (IT-006 T2; diseno-interfaz.md §4)', () => {
  const casos: [VarianteEstadoVacio, string][] = [
    ['sin-datos', 'status'],
    ['sin-resultados', 'status'],
    ['error', 'alert'],
  ];
  for (const [variante, rol] of casos) {
    it(`variante ${variante}: icono decorativo, título, siguiente acción, rol ${rol} y axe sin violaciones`, async () => {
      const f = TestBed.createComponent(Anfitrion);
      f.componentInstance.variante = variante;
      f.detectChanges();
      const el: HTMLElement = f.nativeElement.querySelector('ui-estado-vacio');
      expect(el.getAttribute('data-variante')).toBe(variante);
      expect(el.getAttribute('role')).toBe(rol);
      expect(el.querySelector('svg')?.getAttribute('aria-hidden')).toBe('true');
      expect(el.querySelector('.titulo')?.textContent).toContain('No hay nada aquí');
      expect(el.querySelector('.acciones button')).not.toBeNull();
      expect(await violacionesAxe(f.nativeElement)).toEqual([]);
    });
  }

  it('la acción proyectada responde al clic', () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    f.nativeElement.querySelector('.acciones button').click();
    expect(f.componentInstance.clics).toBe(1);
  });

  it('sin descripción no dibuja el párrafo', () => {
    const f = TestBed.createComponent(Anfitrion);
    f.componentInstance.descripcion = null;
    f.detectChanges();
    expect(f.nativeElement.querySelector('.descripcion')).toBeNull();
  });

  it('sin siguiente acción falla en desarrollo (diseno-interfaz.md §4)', () => {
    const f = TestBed.createComponent(AnfitrionSinAccion);
    expect(() => f.detectChanges()).toThrowError(/siguiente acción/);
  });
});
