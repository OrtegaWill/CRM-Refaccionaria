import { TestBed } from '@angular/core/testing';
import { RES_APLICA } from '../../pruebas/aut';
import { ResultadosDePartes } from './resultados-de-partes';

describe('ResultadosDePartes (IT-561)', () => {
  it('SPEC-AUT-001 §5.1: las acciones del renglón van juntas en el contenedor que envuelve', async () => {
    const f = TestBed.createComponent(ResultadosDePartes);
    f.componentRef.setInput('filas', [RES_APLICA]);
    f.componentRef.setInput('conPase', true);
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    const grupo = (f.nativeElement as HTMLElement).querySelector('.acciones-parte');
    expect(grupo?.querySelector('[data-agregar-a-cotizacion]')).not.toBeNull();
    expect(grupo?.textContent).toContain('Ficha');
  });

  describe('IT-748: doble clic en la fila', () => {
    async function montar(conPase: boolean) {
      const f = TestBed.createComponent(ResultadosDePartes);
      const emitidos = { agregar: 0, abrir: 0 };
      f.componentInstance.agregar.subscribe(() => emitidos.agregar++);
      f.componentInstance.abrir.subscribe(() => emitidos.abrir++);
      f.componentRef.setInput('filas', [RES_APLICA]);
      f.componentRef.setInput('conPase', conPase);
      f.detectChanges();
      await f.whenStable();
      f.detectChanges();
      const el = f.nativeElement as HTMLElement;
      return { f, el, emitidos, celda: el.querySelector<HTMLElement>('[data-indice]')! };
    }
    const doble = (el: Element) =>
      el.dispatchEvent(new MouseEvent('dblclick', { bubbles: true, cancelable: true }));

    it('IT-748: con el pase activo agrega una sola vez y no abre la ficha', async () => {
      const m = await montar(true);
      doble(m.celda);
      expect(m.emitidos).toEqual({ agregar: 1, abrir: 0 });
    });

    it('IT-748: sobre el botón interno no agrega por la fila', async () => {
      const m = await montar(true);
      doble(m.el.querySelector('[data-agregar-a-cotizacion]')!);
      expect(m.emitidos).toEqual({ agregar: 0, abrir: 0 });
    });

    it('IT-748: sin el pase (sin permiso o bandera) el doble clic solo abre la ficha, no agrega', async () => {
      const m = await montar(false);
      doble(m.celda);
      expect(m.emitidos).toEqual({ agregar: 0, abrir: 1 });
    });

    it('IT-748: Enter en la fila sigue abriendo la ficha, no agrega', async () => {
      const m = await montar(true);
      const tabla = m.el.querySelector<HTMLElement>('[role="grid"], [tabindex="0"]')!;
      tabla.focus();
      tabla.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
      tabla.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
      expect(m.emitidos.agregar).toBe(0);
      expect(m.emitidos.abrir).toBe(1);
    });
  });
});
