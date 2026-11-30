import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '../pruebas/axe';
import { OpcionSelector, Selector } from './selector';

@Component({
  imports: [Selector],
  template: `
    <div tabindex="-1" (keydown)="teclasEnPadre.push($event.key)">
      <ui-selector
        etiqueta="Almacén"
        [opciones]="opciones"
        [buscable]="buscable"
        [error]="error"
        [deshabilitado]="deshabilitado"
        [(valor)]="valor"
      />
    </div>
  `,
})
class Anfitrion {
  teclasEnPadre: string[] = [];
  opciones: OpcionSelector[] = [
    { valor: 'a', etiqueta: 'Almacén central' },
    { valor: 'b', etiqueta: 'Bodega norte' },
    { valor: 'c', etiqueta: 'Bodega sur', deshabilitada: true },
    { valor: 'd', etiqueta: 'Sucursal Árbol' },
    { valor: 'e', etiqueta: 'Sucursal centro' },
  ];
  buscable = false;
  error: string | null = null;
  deshabilitado = false;
  valor: string | null = null;
}

function montar(ajuste: (a: Anfitrion) => void = () => undefined) {
  const f = TestBed.createComponent(Anfitrion);
  ajuste(f.componentInstance);
  f.detectChanges();
  const el: HTMLElement = f.nativeElement;
  const control = () => el.querySelector('[role="combobox"]') as HTMLElement;
  const lista = () => document.querySelector('[role="listbox"]') as HTMLElement | null;
  const opciones = () => Array.from(document.querySelectorAll<HTMLElement>('[role="option"]'));
  const activa = () => {
    const id = control().getAttribute('aria-activedescendant');
    return id ? (document.getElementById(id)?.textContent?.trim() ?? null) : null;
  };
  const tecla = (key: string, init: KeyboardEventInit = {}) => {
    const e = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
    control().dispatchEvent(e);
    f.detectChanges();
    return e;
  };
  const escribir = (texto: string) => {
    const input = control() as HTMLInputElement;
    input.value = texto;
    input.dispatchEvent(new Event('input'));
    f.detectChanges();
  };
  return { f, el, control, lista, opciones, activa, tecla, escribir, a: f.componentInstance };
}

describe('Selector (IT-010, criterios 3 y 4; diseno-interfaz.md §4 y §9)', () => {
  for (const buscable of [false, true]) {
    const modo = buscable ? 'con búsqueda' : 'simple';

    describe(modo, () => {
      it('cerrado: combobox con nombre, sin aria-controls, y axe sin violaciones', async () => {
        const { el, control } = montar((a) => (a.buscable = buscable));
        expect(control().getAttribute('aria-expanded')).toBe('false');
        expect(control().hasAttribute('aria-controls')).toBe(false);
        expect(control().getAttribute('aria-autocomplete')).toBe(buscable ? 'list' : null);
        expect(el.querySelector('label')?.textContent).toContain('Almacén');
        expect(await violacionesAxe(el)).toEqual([]);
      });

      it('abierto: listbox con opciones, una activa, y axe sin violaciones', async () => {
        const { el, control, tecla, lista, opciones } = montar((a) => (a.buscable = buscable));
        control().focus();
        tecla('ArrowDown');
        expect(control().getAttribute('aria-expanded')).toBe('true');
        expect(control().getAttribute('aria-controls')).toBe(lista()?.id);
        expect(opciones()).toHaveLength(5);
        expect(control().getAttribute('aria-activedescendant')).toBe(opciones()[0].id);
        expect(await violacionesAxe(document.body)).toEqual([]);
        void el;
      });

      it('con valor elegido: se ve en el control, la opción va seleccionada y arranca activa', () => {
        const { control, tecla, opciones, activa } = montar((a) => {
          a.buscable = buscable;
          a.valor = 'd';
        });
        expect(buscable ? (control() as HTMLInputElement).value : control().textContent).toContain(
          'Sucursal Árbol',
        );
        tecla('ArrowDown');
        expect(opciones().map((o) => o.getAttribute('aria-selected'))).toEqual([
          'false',
          'false',
          'false',
          'true',
          'false',
        ]);
        expect(activa()).toBe('Sucursal Árbol');
      });

      it('error: aria-invalid, mensaje enlazado con aria-describedby y axe sin violaciones', async () => {
        const { el, control } = montar((a) => {
          a.buscable = buscable;
          a.error = 'Elige un almacén para continuar.';
        });
        expect(control().getAttribute('aria-invalid')).toBe('true');
        const msg = el.querySelector('.error') as HTMLElement;
        expect(msg.textContent).toContain('Elige un almacén');
        expect(control().getAttribute('aria-describedby')).toBe(msg.id);
        expect(await violacionesAxe(el)).toEqual([]);
      });

      it('deshabilitado: no se abre con clic ni con teclado y axe sin violaciones', async () => {
        const { el, control, tecla, lista } = montar((a) => {
          a.buscable = buscable;
          a.deshabilitado = true;
        });
        control().click();
        tecla('ArrowDown');
        expect(lista()).toBeNull();
        if (!buscable) expect(control().tabIndex).toBe(-1);
        else expect((control() as HTMLInputElement).disabled).toBe(true);
        expect(await violacionesAxe(el)).toEqual([]);
      });

      it('una sola parada de Tab: el control es lo único enfocable; la lista no recibe Tab', () => {
        const { control, tecla, opciones } = montar((a) => (a.buscable = buscable));
        expect(control().tabIndex).toBe(0);
        tecla('ArrowDown');
        expect(opciones().every((o) => o.tabIndex === -1)).toBe(true);
      });

      it('clic abre y vuelve a cerrar; clic en una opción la elige, cierra y devuelve el foco', () => {
        const { f, control, opciones, lista, a } = montar((x) => (x.buscable = buscable));
        control().click();
        f.detectChanges();
        expect(lista()).not.toBeNull();
        opciones()[3].click();
        f.detectChanges();
        expect(a.valor).toBe('d');
        expect(lista()).toBeNull();
        expect(document.activeElement).toBe(control());
      });

      it('una opción deshabilitada no se elige con clic', () => {
        const { f, control, opciones, a } = montar((x) => (x.buscable = buscable));
        control().click();
        f.detectChanges();
        opciones()[2].click();
        f.detectChanges();
        expect(a.valor).toBeNull();
      });

      it('Flecha abajo abre; Flecha abajo y arriba mueven y saltan las deshabilitadas (criterio 4)', () => {
        const { tecla, activa } = montar((a) => (a.buscable = buscable));
        tecla('ArrowDown');
        expect(activa()).toBe('Almacén central');
        tecla('ArrowDown');
        expect(activa()).toBe('Bodega norte');
        tecla('ArrowDown');
        expect(activa()).toBe('Sucursal Árbol');
        tecla('ArrowUp');
        expect(activa()).toBe('Bodega norte');
      });

      it('Flecha abajo y arriba dan la vuelta en los extremos', () => {
        const { tecla, activa } = montar((a) => (a.buscable = buscable));
        tecla('ArrowDown');
        tecla('ArrowUp');
        expect(activa()).toBe('Sucursal centro');
        tecla('ArrowDown');
        expect(activa()).toBe('Almacén central');
      });

      it('Alt+Flecha abajo abre sin mover y Flecha arriba también abre', () => {
        const { tecla, activa, control } = montar((a) => (a.buscable = buscable));
        tecla('ArrowDown', { altKey: true });
        expect(control().getAttribute('aria-expanded')).toBe('true');
        expect(activa()).toBe('Almacén central');
        tecla('Escape');
        tecla('ArrowUp');
        expect(control().getAttribute('aria-expanded')).toBe('true');
      });

      it('Fin y Inicio van a la última y a la primera habilitadas', () => {
        const { tecla, activa } = montar((a) => (a.buscable = buscable));
        tecla('ArrowDown');
        tecla('End');
        expect(activa()).toBe('Sucursal centro');
        tecla('Home');
        expect(activa()).toBe('Almacén central');
      });

      it('Enter elige la opción activa, cierra y deja el foco en el control', () => {
        const { tecla, control, lista, a } = montar((x) => (x.buscable = buscable));
        control().focus();
        tecla('ArrowDown');
        tecla('ArrowDown');
        tecla('Enter');
        expect(a.valor).toBe('b');
        expect(lista()).toBeNull();
        expect(document.activeElement).toBe(control());
      });

      it('Esc cierra sin cambiar el valor', () => {
        const { tecla, lista, a } = montar((x) => {
          x.buscable = buscable;
          x.valor = 'a';
        });
        tecla('ArrowDown');
        tecla('ArrowDown');
        tecla('Escape');
        expect(lista()).toBeNull();
        expect(a.valor).toBe('a');
      });

      it('Esc con la lista abierta la cierra y no sube al contenedor (un diálogo no se cierra)', () => {
        const { tecla, lista, a } = montar((x) => (x.buscable = buscable));
        tecla('ArrowDown');
        a.teclasEnPadre.length = 0;
        const e = tecla('Escape');
        expect(lista()).toBeNull();
        expect(e.defaultPrevented).toBe(true);
        expect(a.teclasEnPadre).toEqual([]);
      });

      it('Alt+Flecha arriba elige la opción activa y cierra; Alt+Flecha abajo abierta no mueve', () => {
        const { tecla, lista, activa, a } = montar((x) => (x.buscable = buscable));
        tecla('ArrowDown');
        tecla('ArrowDown');
        tecla('ArrowDown', { altKey: true });
        expect(activa()).toBe('Bodega norte');
        tecla('ArrowUp', { altKey: true });
        expect(a.valor).toBe('b');
        expect(lista()).toBeNull();
      });

      it('Esc con la lista cerrada no detiene el evento (lo atiende quien esté detrás)', () => {
        const { tecla } = montar((a) => (a.buscable = buscable));
        expect(tecla('Escape').defaultPrevented).toBe(false);
      });

      it('Tab cierra la lista sin elegir y no la atrapa', () => {
        const { tecla, lista, a } = montar((x) => (x.buscable = buscable));
        tecla('ArrowDown');
        const e = tecla('Tab');
        expect(lista()).toBeNull();
        expect(e.defaultPrevented).toBe(false);
        expect(a.valor).toBeNull();
      });

      it('perder el foco cierra la lista', () => {
        const { f, control, lista } = montar((a) => (a.buscable = buscable));
        control().focus();
        control().click();
        f.detectChanges();
        control().dispatchEvent(new FocusEvent('blur'));
        f.detectChanges();
        expect(lista()).toBeNull();
      });

      it('un clic fuera cierra la lista', () => {
        const { f, control, lista } = montar((a) => (a.buscable = buscable));
        control().click();
        f.detectChanges();
        document.body.click();
        f.detectChanges();
        expect(lista()).toBeNull();
      });
    });
  }

  describe('simple: escribir para saltar', () => {
    it('una letra salta a la primera opción con esa inicial y abre la lista', () => {
      const { tecla, activa, control } = montar();
      tecla('b');
      expect(control().getAttribute('aria-expanded')).toBe('true');
      expect(activa()).toBe('Bodega norte');
    });

    it('la misma letra repetida avanza a la siguiente con esa inicial, sin las deshabilitadas', () => {
      const { tecla, activa } = montar();
      tecla('s');
      expect(activa()).toBe('Sucursal Árbol');
      tecla('s');
      expect(activa()).toBe('Sucursal centro');
      tecla('s');
      expect(activa()).toBe('Sucursal Árbol');
    });

    it('prefijo con acento: «sucursal a» llega a «Árbol»', () => {
      const { tecla, activa } = montar();
      for (const c of 'sucursal ') tecla(c);
      tecla('A');
      expect(activa()).toBe('Sucursal Árbol');
    });

    it('tras una pausa el prefijo se reinicia', () => {
      vi.useFakeTimers();
      try {
        const { tecla, activa } = montar();
        tecla('b');
        vi.advanceTimersByTime(700);
        tecla('a');
        expect(activa()).toBe('Almacén central');
      } finally {
        vi.useRealTimers();
      }
    });

    it('Espacio abre y, con la lista abierta, elige', () => {
      const { tecla, a, lista } = montar();
      tecla(' ');
      expect(lista()).not.toBeNull();
      tecla('ArrowDown');
      tecla(' ');
      expect(a.valor).toBe('b');
    });

    it('Enter con la lista cerrada la abre', () => {
      const { tecla, lista } = montar();
      tecla('Enter');
      expect(lista()).not.toBeNull();
    });

    it('teclas con Ctrl o Meta no saltan', () => {
      const { tecla, lista } = montar();
      tecla('b', { ctrlKey: true });
      expect(lista()).toBeNull();
    });
  });

  describe('con búsqueda', () => {
    it('escribir filtra sin importar mayúsculas ni acentos, y activa la primera coincidencia', () => {
      const { f, escribir, opciones, activa, control } = montar((a) => (a.buscable = true));
      escribir('ARBOL');
      expect(opciones().map((o) => o.textContent?.trim())).toEqual(['Sucursal Árbol']);
      expect(activa()).toBe('Sucursal Árbol');
      expect(control().getAttribute('aria-expanded')).toBe('true');
      escribir('bodega');
      expect(opciones()).toHaveLength(2);
      void f;
    });

    it('sin coincidencias muestra el texto vacío como una opción deshabilitada, y axe sin violaciones', async () => {
      const { escribir, opciones, tecla, a } = montar((x) => (x.buscable = true));
      escribir('zzz');
      expect(opciones()).toHaveLength(1);
      expect(opciones()[0].textContent).toContain('Sin coincidencias');
      expect(opciones()[0].getAttribute('aria-disabled')).toBe('true');
      expect(await violacionesAxe(document.body)).toEqual([]);
      tecla('Enter');
      expect(a.valor).toBeNull();
    });

    it('filtrar y Enter elige la coincidencia', () => {
      const { escribir, tecla, a, control } = montar((x) => (x.buscable = true));
      escribir('centro');
      tecla('Enter');
      expect(a.valor).toBe('e');
      expect((control() as HTMLInputElement).value).toBe('Sucursal centro');
    });

    it('Esc descarta lo escrito y vuelve a la etiqueta del valor elegido', () => {
      const { escribir, tecla, control } = montar((x) => {
        x.buscable = true;
        x.valor = 'a';
      });
      escribir('bod');
      expect((control() as HTMLInputElement).value).toBe('bod');
      tecla('Escape');
      expect((control() as HTMLInputElement).value).toBe('Almacén central');
    });

    it('Espacio y letras escriben, no eligen ni saltan', () => {
      const { tecla, a } = montar((x) => (x.buscable = true));
      tecla('ArrowDown');
      expect(tecla(' ').defaultPrevented).toBe(false);
      expect(tecla('b').defaultPrevented).toBe(false);
      expect(a.valor).toBeNull();
    });

    it('Inicio y Fin con la lista cerrada editan el texto (no se interceptan)', () => {
      const { tecla } = montar((x) => (x.buscable = true));
      expect(tecla('Home').defaultPrevented).toBe(false);
      expect(tecla('End').defaultPrevented).toBe(false);
    });
  });

  it('[(valor)] se actualiza desde fuera y el control lo refleja', () => {
    @Component({
      imports: [Selector],
      template: `<ui-selector etiqueta="Almacén" [opciones]="opciones" [(valor)]="valor" />`,
    })
    class AnfitrionSenal {
      opciones: OpcionSelector[] = [
        { valor: 'a', etiqueta: 'Uno' },
        { valor: 'b', etiqueta: 'Dos' },
      ];
      valor = signal<string | null>(null);
    }
    const f = TestBed.createComponent(AnfitrionSenal);
    f.detectChanges();
    f.componentInstance.valor.set('b');
    f.detectChanges();
    expect(f.nativeElement.querySelector('[role="combobox"]').textContent).toContain('Dos');
  });

  it('sin valor muestra el marcador', () => {
    const { control } = montar();
    expect(control().textContent).toContain('Elige una opción');
  });
});
