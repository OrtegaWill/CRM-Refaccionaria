import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { NotificacionServicio, Notificaciones, SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { Muestra } from './muestra';

/**
 * La región de notificaciones ya no es de la muestra: la pone el cascarón una sola vez (IT-012).
 * Aquí se monta junto a la muestra, como en la aplicación.
 */
@Component({
  imports: [Muestra, Notificaciones],
  template: '<app-muestra /><ui-notificaciones />',
})
class Anfitrion {}

/** Cuántos botones primarios hay dentro de cada zona (IT-006, M-6). */
function primariosPorZona(raiz: ParentNode): number[] {
  return Array.from(raiz.querySelectorAll('[data-zona]')).map(
    (z) => z.querySelectorAll('button[data-variante="primario"]').length,
  );
}

describe('Muestra del Design System (IT-002, T5; IT-006, T6)', () => {
  it('muestra cada componente y axe no marca violaciones', async () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    const el: HTMLElement = f.nativeElement;
    expect(el.querySelectorAll('button[uiBoton]').length).toBeGreaterThanOrEqual(10);
    expect(el.querySelectorAll('ui-campo')).toHaveLength(5);
    expect(el.querySelectorAll('ui-insignia')).toHaveLength(5);
    expect(el.querySelectorAll('ui-aviso')).toHaveLength(4);
    expect(el.querySelectorAll('kbd[uiTecla]').length).toBeGreaterThanOrEqual(4);
    // IT-006: componentes nuevos
    expect(el.querySelectorAll('ui-busqueda')).toHaveLength(2);
    expect(el.querySelector('ui-busqueda[data-tamano="principal"]')).not.toBeNull();
    expect(el.querySelector('ui-busqueda[data-tamano="lista"]')).not.toBeNull();
    expect(el.querySelectorAll('ui-tabla')).toHaveLength(1);
    expect(el.querySelectorAll('ui-estado-vacio').length).toBeGreaterThanOrEqual(3);
    expect(el.querySelectorAll('ui-esqueleto')).toHaveLength(2);
    // IT-010: componentes nuevos
    expect(el.querySelectorAll('ui-selector')).toHaveLength(4);
    expect(el.querySelectorAll('ui-selector input[role="combobox"]')).toHaveLength(1);
    expect(el.querySelectorAll('ui-segmentado[role="radiogroup"]')).toHaveLength(2);
    expect(el.querySelectorAll('ui-pestanas [role="tablist"]')).toHaveLength(2);
    expect(el.querySelectorAll('ui-contador')).toHaveLength(4);
    expect(el.querySelectorAll('ui-contador[data-tamano="compacto"]')).toHaveLength(1);
    expect(el.querySelectorAll('ui-notificaciones [aria-live="polite"]')).toHaveLength(1);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('el botón de la muestra muestra una notificación breve en la región aria-live (IT-010)', () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    const el: HTMLElement = f.nativeElement;
    const boton = el.querySelector('#m-notificacion ~ .fila button') as HTMLButtonElement;
    boton.focus();
    boton.click();
    f.detectChanges();
    expect(el.querySelector('ui-notificaciones [aria-live] .texto')?.textContent).toContain(
      'Cambios guardados',
    );
    expect(document.activeElement).toBe(boton);
    TestBed.inject(NotificacionServicio).limpiar();
  });

  it('un solo botón primario por zona, y ningún primario fuera de una zona (M-6, criterio 10)', () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    const el: HTMLElement = f.nativeElement;
    const porZona = primariosPorZona(el);
    expect(porZona.length).toBeGreaterThanOrEqual(6);
    porZona.forEach((n) => expect(n).toBeLessThanOrEqual(1));
    const primarios = el.querySelectorAll('button[data-variante="primario"]');
    const enZona = el.querySelectorAll('[data-zona] button[data-variante="primario"]');
    expect(primarios.length).toBe(enZona.length);
  });

  it('el panel, el diálogo y la confirmación de la muestra también tienen un primario por zona', async () => {
    const f = TestBed.createComponent(Anfitrion);
    f.detectChanges();
    const botones = Array.from(
      f.nativeElement.querySelectorAll('#m-superposiciones ~ .fila button'),
    );
    expect(botones).toHaveLength(3);
    for (const boton of botones as HTMLButtonElement[]) {
      boton.click();
      f.detectChanges();
      await f.whenStable();
      f.detectChanges();
      const abierto = document.querySelector('.cdk-overlay-container') as HTMLElement;
      const zonas = primariosPorZona(abierto);
      expect(zonas.length).toBeGreaterThanOrEqual(1);
      zonas.forEach((n) => expect(n).toBe(1));
      expect(await violacionesAxe(abierto)).toEqual([]);
      TestBed.inject(SuperposicionServicio).cerrarTodo();
      f.detectChanges();
    }
  });
});
