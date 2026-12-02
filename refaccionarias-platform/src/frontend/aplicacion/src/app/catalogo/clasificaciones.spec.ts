import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Clasificaciones } from './clasificaciones';

const C = `${API}/cat/categorias`;
const CAT = {
  id: 'cat-1',
  clave: 'C1',
  nombre: 'Categoría de prueba',
  padreId: null,
  activo: true,
  version: 3,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(p = ['cat.producto.consultar', 'cat.producto.administrar']) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Clasificaciones);
  f.detectChanges();
  ctl.expectOne(`${C}?pagina=1&tamano=50`).flush(pagina([CAT]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function abrirCategoria(m: Awaited<ReturnType<typeof montar>>, texto: string) {
  boton(m.el, texto)?.click();
  await asentar(m.f);
  m.ctl.expectOne(`${C}?pagina=1&tamano=200`).flush(pagina([CAT]));
  await asentar(m.f);
}

describe('Clasificaciones (IT-024; SPEC-CAT-001 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('H7: con ?clasificacion=unidades abre directo las unidades de medida (el enlace del producto)', async () => {
    const ctl = configurar([{ path: 'clasificaciones', component: Clasificaciones }]);
    await conSesion(ctl, permisos('cat.producto.consultar', 'cat.producto.administrar'));
    const h = await RouterTestingHarness.create('/clasificaciones?clasificacion=unidades');
    const f = h.fixture;
    ctl.expectOne(`${API}/cat/unidades?pagina=1&tamano=50`).flush(pagina([]));
    await asentar(f);
    expect((f.nativeElement as HTMLElement).textContent).toContain('Unidades de medida');
    ctl.expectNone(`${C}?pagina=1&tamano=50`);
  });

  it('lista categorías y cambia a marcas y a unidades con la misma pantalla', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Categoría de prueba');
    boton(m.el, 'Marcas')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${API}/cat/marcas?pagina=1&tamano=50`).flush(pagina([]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Todavía no hay marcas');
    boton(m.el, 'Unidades de medida')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${API}/cat/unidades?pagina=1&tamano=50`).flush(pagina([]));
  });

  it('alta de categoría con padre: clave y nombre obligatorios, cuerpo del contrato', async () => {
    const m = await montar();
    await abrirCategoria(m, 'Nueva categoría');
    boton(panel(), 'Crear categoría')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Escribe la clave');
    m.ctl.expectNone(C);
    escribir(campoPorEtiqueta(panel(), 'Clave'), 'C2');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Subcategoría');
    boton(panel(), 'Crear categoría')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(C);
    expect(q.request.body).toEqual({ clave: 'C2', nombre: 'Subcategoría', padreId: null });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('desactivar manda activo:false con version; un 422 en_uso se explica', async () => {
    const m = await montar();
    await abrirCategoria(m, 'Editar Categoría de prueba');
    (panel().querySelector('[data-activo]') as HTMLInputElement).click();
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${C}/cat-1`);
    expect(q.request.body).toEqual({ activo: false, version: 3 });
    q.flush({ codigo: 'cat.clasificacion.en_uso' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('conceptos activos');
  });

  it('unidades: una conversión con factor no positivo no sale', async () => {
    const m = await montar();
    boton(m.el, 'Unidades de medida')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${API}/cat/unidades?pagina=1&tamano=50`).flush(pagina([]));
    await asentar(m.f);
    boton(m.el, 'Nueva unidad de medida')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/cat/unidades?pagina=1&tamano=200`)
      .flush(pagina([{ id: 'um-2', clave: 'CJA', nombre: 'Caja', activo: true, version: 1 }]));
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Clave'), 'PZA');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Pieza');
    boton(panel(), 'Agregar conversión')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Factor 1'), '0');
    boton(panel(), 'Crear unidad de medida')?.click();
    await asentar(m.f);
    expect(panel().querySelector('[data-error-conversion]')).not.toBeNull();
    m.ctl.expectNone(`${API}/cat/unidades`);
  });

  it('sin cat.producto.administrar no hay alta ni edición', async () => {
    const m = await montar(['cat.producto.consultar']);
    expect(boton(m.el, 'Nueva categoría')).toBeNull();
    expect(boton(m.el, 'Editar Categoría de prueba')).toBeNull();
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrirCategoria(m, 'Nueva categoría');
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
