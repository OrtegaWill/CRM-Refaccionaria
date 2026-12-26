import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { textoDeEstilos } from '../pruebas/estilos';
import { ActivacionPestanas, Pestana, Pestanas } from './pestanas';

@Component({
  imports: [Pestanas],
  template: `
    <ui-pestanas
      etiqueta="Secciones de la ficha"
      [pestanas]="secciones"
      [activacion]="activacion"
      [(activa)]="activa"
    >
      <p class="contenido">Contenido de {{ activa }}</p>
    </ui-pestanas>
  `,
})
class Anfitrion {
  secciones: Pestana[] = [
    { clave: 'datos', etiqueta: 'Datos' },
    { clave: 'historial', etiqueta: 'Historial' },
    { clave: 'notas', etiqueta: 'Notas' },
  ];
  activacion: ActivacionPestanas = 'automatica';
  activa: string | null = 'datos';
}

function montar(ajuste: (a: Anfitrion) => void = () => undefined) {
  const f = TestBed.createComponent(Anfitrion);
  ajuste(f.componentInstance);
  f.detectChanges();
  const el: HTMLElement = f.nativeElement;
  const tabs = () => Array.from(el.querySelectorAll<HTMLButtonElement>('[role="tab"]'));
  const tecla = (indice: number, key: string) => {
    tabs()[indice].focus();
    tabs()[indice].dispatchEvent(
      new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }),
    );
    f.detectChanges();
  };
  return { f, el, tabs, tecla, a: f.componentInstance };
}

describe('Pestanas (IT-010, criterios 3 y 4; diseno-interfaz.md §4 y §9)', () => {
  it('tablist, tab y tabpanel enlazados, con axe sin violaciones', async () => {
    const { el, tabs } = montar();
    const lista = el.querySelector('[role="tablist"]') as HTMLElement;
    const panel = el.querySelector('[role="tabpanel"]') as HTMLElement;
    expect(lista.getAttribute('aria-label')).toBe('Secciones de la ficha');
    expect(tabs().map((t) => t.getAttribute('aria-selected'))).toEqual(['true', 'false', 'false']);
    expect(tabs()[0].getAttribute('aria-controls')).toBe(panel.id);
    expect(panel.getAttribute('aria-labelledby')).toBe(tabs()[0].id);
    expect(panel.textContent).toContain('Contenido de datos');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('sin activa, queda la primera habilitada', () => {
    const { tabs } = montar((a) => {
      a.activa = null;
      a.secciones[0] = { ...a.secciones[0], deshabilitada: true };
    });
    expect(tabs().map((t) => t.getAttribute('aria-selected'))).toEqual(['false', 'true', 'false']);
  });

  it('una sola parada de Tab en la lista (criterio 4)', () => {
    const { tabs } = montar((a) => (a.activa = 'historial'));
    expect(tabs().map((t) => t.tabIndex)).toEqual([-1, 0, -1]);
  });

  it('clic elige la pestaña y cambia el panel enlazado', () => {
    const { f, el, tabs, a } = montar();
    tabs()[2].click();
    f.detectChanges();
    expect(a.activa).toBe('notas');
    const panel = el.querySelector('[role="tabpanel"]') as HTMLElement;
    expect(panel.getAttribute('aria-labelledby')).toBe(tabs()[2].id);
    expect(panel.textContent).toContain('Contenido de notas');
  });

  describe('activación automática', () => {
    it('Flecha derecha mueve el foco y elige', () => {
      const { tecla, a, tabs } = montar();
      tecla(0, 'ArrowRight');
      expect(a.activa).toBe('historial');
      expect(document.activeElement).toBe(tabs()[1]);
    });

    it('Flecha izquierda, con vuelta al extremo', () => {
      const { tecla, a } = montar();
      tecla(0, 'ArrowLeft');
      expect(a.activa).toBe('notas');
      tecla(2, 'ArrowRight');
      expect(a.activa).toBe('datos');
    });

    it('Inicio y Fin', () => {
      const { tecla, a } = montar((x) => (x.activa = 'historial'));
      tecla(1, 'End');
      expect(a.activa).toBe('notas');
      tecla(2, 'Home');
      expect(a.activa).toBe('datos');
    });

    it('salta las pestañas deshabilitadas', () => {
      const { tecla, a } = montar(
        (x) => (x.secciones[1] = { ...x.secciones[1], deshabilitada: true }),
      );
      tecla(0, 'ArrowRight');
      expect(a.activa).toBe('notas');
    });
  });

  describe('activación manual', () => {
    it('las flechas mueven el foco sin elegir, y Tab apunta a la pestaña con foco', () => {
      const { tecla, a, tabs } = montar((x) => (x.activacion = 'manual'));
      tecla(0, 'ArrowRight');
      expect(a.activa).toBe('datos');
      expect(document.activeElement).toBe(tabs()[1]);
      expect(tabs().map((t) => t.tabIndex)).toEqual([-1, 0, -1]);
      expect(tabs().map((t) => t.getAttribute('aria-selected'))).toEqual([
        'true',
        'false',
        'false',
      ]);
    });

    it('Enter elige la pestaña con foco', () => {
      const { tecla, a } = montar((x) => (x.activacion = 'manual'));
      tecla(0, 'ArrowRight');
      tecla(1, 'Enter');
      expect(a.activa).toBe('historial');
    });

    it('Espacio elige la pestaña con foco', () => {
      const { tecla, a } = montar((x) => (x.activacion = 'manual'));
      tecla(0, 'End');
      tecla(2, ' ');
      expect(a.activa).toBe('notas');
    });

    it('al salir de la lista, Tab vuelve a la pestaña activa', () => {
      const { f, tecla, tabs } = montar((x) => (x.activacion = 'manual'));
      tecla(0, 'ArrowRight');
      tabs()[1].dispatchEvent(
        new FocusEvent('focusout', { bubbles: true, relatedTarget: document.body }),
      );
      f.detectChanges();
      expect(tabs().map((t) => t.tabIndex)).toEqual([0, -1, -1]);
    });
  });

  it('una pestaña deshabilitada no se elige', async () => {
    const { f, el, tabs, a } = montar(
      (x) => (x.secciones[1] = { ...x.secciones[1], deshabilitada: true }),
    );
    tabs()[1].click();
    f.detectChanges();
    expect(a.activa).toBe('datos');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('otras teclas no hacen nada', () => {
    const { tecla, a } = montar();
    tecla(0, 'a');
    expect(a.activa).toBe('datos');
  });
  it('D14: con muchas pestañas la lista se desplaza sola y no ensancha la página', () => {
    montar();
    const css = textoDeEstilos();
    expect(css).toMatch(/\.lista[^{}]*\{[^}]*overflow-x:\s*auto/);
    expect(css).toMatch(/\.pestana[^{}]*\{[^}]*flex:\s*none/);
    expect(css).toMatch(/\[_nghost[^{}]*\]\s*\{[^}]*min-width:\s*0/);
  });
});
