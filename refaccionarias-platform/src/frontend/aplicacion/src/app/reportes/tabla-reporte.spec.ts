import { TestBed } from '@angular/core/testing';
import type { ColumnaDeReporte, FilaDeReporte } from '@nucleo/reportes';
import { TablaReporte } from './tabla-reporte';

/** IT-756 (fase B de IT-747): la fila activa de la tabla de un reporte se guarda por clave del registro, no por índice. */
const COLUMNAS: ColumnaDeReporte[] = [
  { clave: 'folio', titulo: 'Folio', tipo: 'codigo' },
  { clave: 'ventaNeta', titulo: 'Venta neta', tipo: 'importe' },
];
const D1: FilaDeReporte = { folio: 'V-1', ventaNeta: 10, documentoId: 'd-1' };
const D2: FilaDeReporte = { folio: 'V-2', ventaNeta: 20, documentoId: 'd-2' };
const D3: FilaDeReporte = { folio: 'V-3', ventaNeta: 30, documentoId: 'd-3' };
const S1: FilaDeReporte = { folio: 'S-1', ventaNeta: 1 };
const S2: FilaDeReporte = { folio: 'S-2', ventaNeta: 2 };
const S3: FilaDeReporte = { folio: 'S-3', ventaNeta: 3 };

async function montar(filas: FilaDeReporte[]) {
  const f = TestBed.createComponent(TablaReporte);
  f.componentRef.setInput('etiqueta', 'Ventas');
  f.componentRef.setInput('columnas', COLUMNAS);
  f.componentRef.setInput('filas', filas);
  f.componentRef.setInput('totales', {});
  f.componentRef.setInput('total', filas.length);
  f.componentRef.setInput('puedeAbrir', true);
  f.detectChanges();
  await f.whenStable();
  const el = f.nativeElement as HTMLElement;
  return {
    f,
    el,
    cambiar: async (nuevas: FilaDeReporte[]) => {
      f.componentRef.setInput('filas', nuevas);
      f.detectChanges();
      await f.whenStable();
    },
    filas: () => [...el.querySelectorAll<HTMLElement>('tbody tr[data-fila]')],
    activas: () =>
      [...el.querySelectorAll<HTMLElement>('tbody tr[aria-current="true"]')].map((t) =>
        t.textContent?.replace(/\s+/g, ' ').trim(),
      ),
  };
}

const clic = (el: Element) => el.dispatchEvent(new MouseEvent('click', { bubbles: true }));
const tecla = (el: Element, key: string) =>
  el.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));

describe('IT-756 · tabla-reporte: fila activa por clave del registro', () => {
  it('prueba 1: el clic en la fila de D2 la deja activa (aria-current y clase) sin foco', async () => {
    const m = await montar([D1, D2, D3]);
    clic(m.filas()[1]);
    m.f.detectChanges();
    expect(m.filas()[1].getAttribute('aria-current')).toBe('true');
    expect(m.filas()[1].classList).toContain('activa');
    expect(m.filas()[1].tabIndex).toBe(0);
    expect(document.activeElement).not.toBe(m.filas()[1]);
    expect(m.activas()).toHaveLength(1);
  });

  it('prueba 2: al reordenar, D2 sigue siendo la activa aunque cambie de posición', async () => {
    const m = await montar([D1, D2, D3]);
    clic(m.filas()[1]);
    await m.cambiar([D3, D1, D2]);
    expect(m.filas()[2].getAttribute('aria-current')).toBe('true');
    expect(m.filas()[2].textContent).toContain('V-2');
    expect(m.filas()[1].getAttribute('aria-current')).toBeNull();
    expect(m.activas()).toHaveLength(1);
  });

  it('prueba 3: si D2 desaparece se limpia y, aunque vuelva, no reaparece sola', async () => {
    const m = await montar([D1, D2, D3]);
    clic(m.filas()[1]);
    await m.cambiar([D1, D3]);
    expect(m.activas()).toEqual([]);
    await m.cambiar([D1, D2, D3]);
    expect(m.activas()).toEqual([]);
  });

  it('prueba 4: sin documentoId, la clave por valores mantiene la activa tras reordenar (y no es el índice)', async () => {
    const m = await montar([S1, S2, S3]);
    clic(m.filas()[1]);
    await m.cambiar([S3, S1, S2]);
    expect(m.activas()).toHaveLength(1);
    expect(m.filas()[2].getAttribute('aria-current')).toBe('true');
    expect(m.filas()[2].textContent).toContain('S-2');
  });

  it('prueba 5: ArrowDown va a la siguiente del registro activo y el doble clic abre', async () => {
    const m = await montar([D1, D2, D3]);
    const abiertas: FilaDeReporte[] = [];
    m.f.componentInstance.abrir.subscribe((x) => abiertas.push(x));
    clic(m.filas()[1]);
    await m.cambiar([D3, D1, D2]); // D2 queda al final
    tecla(m.filas()[2], 'ArrowUp'); // desde D2 (posición 2) sube a la 1, no desde la 1 original
    m.f.detectChanges();
    expect(m.filas()[1].getAttribute('aria-current')).toBe('true');
    expect(m.filas()[1].textContent).toContain('V-1');
    tecla(m.filas()[1], 'ArrowDown');
    m.f.detectChanges();
    expect(m.filas()[2].textContent).toContain('V-2');
    expect(m.filas()[2].getAttribute('aria-current')).toBe('true');
    m.filas()[0].dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
    expect(abiertas).toEqual([D3]);
  });
});
