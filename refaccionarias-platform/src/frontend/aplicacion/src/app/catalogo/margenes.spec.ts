import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  componenteDe,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Margenes } from './margenes';

const M = `${API}/cat/margenes-minimos`;
const CAT = { id: 'cat-1', clave: 'C1', nombre: 'Categoría de prueba', activo: true, version: 1 };
const DE_CATEGORIA = {
  id: 'm-1',
  conceptoId: null,
  categoriaId: 'cat-1',
  porcentaje: 20,
  version: 2,
};
const DE_PRODUCTO = {
  id: 'm-2',
  conceptoId: 'c-1',
  categoriaId: null,
  porcentaje: 12.5,
  version: 1,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(
  margenes: object[] = [DE_CATEGORIA, DE_PRODUCTO],
  concedidos = ['cat.costo.consultar', 'cat.precio.administrar'],
) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...concedidos));
  const f = TestBed.createComponent(Margenes);
  f.detectChanges();
  ctl.expectOne(`${API}/cat/categorias?pagina=1&tamano=200`).flush(pagina([CAT]));
  await asentar(f);
  ctl.expectOne(`${M}?pagina=1&tamano=50`).flush(pagina(margenes));
  await asentar(f);
  for (const q of ctl.match(`${API}/cat/conceptos/c-1`))
    q.flush({ id: 'c-1', codigo: 'P-001', nombre: 'Producto de prueba' });
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Margen mínimo (IT-029 C6; SPEC-CAT-001 §5.1 y §9, FR-CAT-011)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista el margen de categorías y de productos con su nombre', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Categoría de prueba');
    expect(m.el.textContent).toContain('20 %');
    expect(m.el.textContent).toContain('P-001 · Producto de prueba');
    expect(m.el.textContent).toContain('12.5 %');
  });

  it('sin cat.costo.consultar no se ve, no se pide nada y no se envía nada', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('cat.producto.consultar', 'cat.producto.administrar'));
    const f = TestBed.createComponent(Margenes);
    f.detectChanges();
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('No tienes permiso');
    expect(boton(el, 'Fijar un margen')).toBeNull();
    expect(el.textContent).not.toContain('%');
    ctl.expectNone((r) => r.url.includes('margenes-minimos'));
    ctl.expectNone((r) => r.method !== 'GET' || r.url.includes('/cat/'));
  });

  it('DEC-209: sin cat.precio.administrar se consulta el margen y no se ofrece cambiarlo', async () => {
    const m = await montar(undefined, ['cat.costo.consultar']);
    expect(m.el.textContent).toContain('20 %');
    expect(m.el.querySelector('[data-solo-consulta]')).not.toBeNull();
    expect(boton(m.el, 'Fijar un margen')).toBeNull();
    expect(boton(m.el, 'Cambiar el margen de Categoría de prueba')).toBeNull();
    expect(m.el.textContent).not.toContain('Acciones');
    // Enter sobre una fila tampoco abre el formulario.
    const rejilla = m.el.querySelector('[role="grid"]') as HTMLElement;
    for (const key of ['ArrowDown', 'Enter']) {
      rejilla.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true }));
      await asentar(m.f);
    }
    expect(panel()).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('DEC-209: sin cat.precio.administrar y sin márgenes, el estado vacío no ofrece fijar uno', async () => {
    const m = await montar([], ['cat.costo.consultar']);
    expect(boton(m.el, 'Fijar un margen')).toBeNull();
    boton(m.el, 'Volver a cargar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${M}?pagina=1&tamano=50`).flush(pagina([]));
    await asentar(m.f);
    expect(panel()).toBeNull();
  });

  it('DEC-209: cat.precio.administrar sin cat.costo.consultar no muestra ni pide el margen', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('cat.precio.administrar'));
    const f = TestBed.createComponent(Margenes);
    f.detectChanges();
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('No tienes permiso');
    expect(boton(el, 'Fijar un margen')).toBeNull();
    ctl.expectNone((r) => r.url.includes('margenes-minimos'));
  });

  it('fijar el de una categoría nueva: PUT con categoriaId y porcentaje, sin version', async () => {
    const m = await montar([]);
    boton(m.el, 'Fijar un margen')?.click();
    await asentar(m.f);
    boton(panel(), 'Fijar margen')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Elige la categoría');
    expect(panel().textContent).toContain('de 0 a menos de 100');
    m.ctl.expectNone(M);
    const c = componenteDe<{ categoriaId: { set(v: string): void } }>(
      panel().querySelector('app-margen-formulario') as Element,
    );
    c.categoriaId.set('cat-1');
    escribir(campoPorEtiqueta(panel(), 'Margen mínimo (%)'), '100');
    boton(panel(), 'Fijar margen')?.click();
    await asentar(m.f);
    m.ctl.expectNone(M);
    escribir(campoPorEtiqueta(panel(), 'Margen mínimo (%)'), '25.5');
    boton(panel(), 'Fijar margen')?.click();
    await asentar(m.f);
    // El destino aún no tiene margen: la consulta previa viene vacía.
    m.ctl.expectOne(`${M}?pagina=1&tamano=1&categoriaId=cat-1`).flush(pagina([]));
    await asentar(m.f);
    const q = m.ctl.expectOne(M);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ categoriaId: 'cat-1', porcentaje: 25.5 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('cambiar uno existente manda su version y el mismo destino', async () => {
    const m = await montar();
    boton(m.el, 'Cambiar el margen de Categoría de prueba')?.click();
    await asentar(m.f);
    expect(panel().querySelector('[data-destino]')?.textContent).toContain('Categoría de prueba');
    escribir(campoPorEtiqueta(panel(), 'Margen mínimo (%)'), '30');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(M);
    expect(q.request.body).toEqual({ categoriaId: 'cat-1', porcentaje: 30, version: 2 });
  });

  it('un error al listar se dice como error, no como «todavía no hay»', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('cat.costo.consultar'));
    const f = TestBed.createComponent(Margenes);
    f.detectChanges();
    ctl.expectOne(`${API}/cat/categorias?pagina=1&tamano=200`).flush(pagina([]));
    await asentar(f);
    ctl.expectOne(`${M}?pagina=1&tamano=50`).flush({}, { status: 403, statusText: 'x' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.textContent).not.toContain('Todavía no hay márgenes');
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Fijar un margen')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
