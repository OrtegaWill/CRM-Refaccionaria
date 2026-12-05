import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton, configurar, escribir, limpiar } from '../../pruebas/aplicacion';
import { pagina } from '../../pruebas/ter-cat';
import { SelectorConcepto } from './selector-concepto';

const url = (q: string) => `${API}/cat/conceptos?pagina=1&tamano=20&q=${q}`;
const A = { id: 'c-a', codigo: 'A-1', nombre: 'Balata ficticia' };
const B = { id: 'c-b', codigo: 'B-1', nombre: 'Muelle ficticio' };

async function montar() {
  const ctl = configurar();
  const f = TestBed.createComponent(SelectorConcepto);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const buscar = async (q: string) => {
    const input = el.querySelector('ui-busqueda input') as HTMLInputElement;
    escribir(input, q);
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    await asentar(f);
    return ctl.expectOne(url(q));
  };
  const mostrado = () => (el.querySelector('ui-selector') as HTMLElement).textContent ?? '';
  return { f, ctl, el, buscar, mostrado };
}

describe('IT-315 B: selector de concepto (diseno-interfaz §2 y §8)', () => {
  afterEach(limpiar);

  it('B1: tras buscar otra cosa, el elegido se sigue viendo', async () => {
    const m = await montar();
    (await m.buscar('A-1')).flush(pagina([A]));
    await asentar(m.f);
    m.f.componentInstance.valor.set('c-a');
    (await m.buscar('B-1')).flush(pagina([B]));
    await asentar(m.f);
    expect(m.f.componentInstance.valor()).toBe('c-a');
    expect(m.mostrado()).toContain('A-1 · Balata ficticia');
  });

  it('B1: lo elegido mientras la búsqueda iba en camino también se conserva', async () => {
    const m = await montar();
    (await m.buscar('A-1')).flush(pagina([A]));
    await asentar(m.f);
    const segunda = await m.buscar('B-1');
    m.f.componentInstance.valor.set('c-a');
    segunda.flush(pagina([B]));
    await asentar(m.f);
    expect(m.mostrado()).toContain('A-1 · Balata ficticia');
  });

  it('B2: la respuesta atrasada de la búsqueda anterior no se aplica', async () => {
    const m = await montar();
    const primera = await m.buscar('A-1');
    const segunda = await m.buscar('B-1');
    segunda.flush(pagina([B]));
    await asentar(m.f);
    primera.flush(pagina([A]));
    await asentar(m.f);
    const opciones = (m.f.componentInstance as unknown as { opciones(): { valor: string }[] })
      .opciones()
      .map((o) => o.valor);
    expect(opciones).toEqual(['c-b']);
  });

  it('B2: sin resultados se dice; un fallo se dice, deja reintentar y no quita lo elegido', async () => {
    const m = await montar();
    (await m.buscar('A-1')).flush(pagina([A]));
    await asentar(m.f);
    m.f.componentInstance.valor.set('c-a');
    (await m.buscar('Z-9')).flush(pagina([]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-resultados]')?.textContent).toContain('Z-9');
    (await m.buscar('B-1')).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-resultados]')).toBeNull();
    expect(m.el.querySelector('[data-error-busqueda]')).not.toBeNull();
    expect(m.mostrado()).toContain('A-1 · Balata ficticia');
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(url('B-1')).flush(pagina([B]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-busqueda]')).toBeNull();
  });
});
