import { TestBed } from '@angular/core/testing';
import type { PoliticaDePrecioSucursal } from '@nucleo/catalogo';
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
import { PoliticasDeSucursal } from './politicas-sucursal';

const POL = `${API}/cat/politicas-precio-sucursal`;
const LISTA = {
  id: 'lista-a',
  clave: 'MOS',
  nombre: 'Lista ficticia',
  descripcion: null,
  monedaId: 'mxn',
  activa: true,
  version: 1,
};
const CAT = { id: 'cat-1', clave: 'C1', nombre: 'Categoría ficticia', activo: true, version: 1 };
const DE_LISTA: PoliticaDePrecioSucursal = {
  id: 'pol-1',
  listaPrecioId: 'lista-a',
  categoriaId: null,
  variacionMinPct: -10,
  variacionMaxPct: 5,
  activa: true,
  vigenteDesde: '2026-01-01T06:00:00Z',
  version: 3,
};
const DE_CATEGORIA: PoliticaDePrecioSucursal = {
  ...DE_LISTA,
  id: 'pol-2',
  categoriaId: 'cat-1',
  variacionMinPct: -3.25,
  variacionMaxPct: 2.5,
  activa: false,
  version: 1,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(lista = [DE_LISTA, DE_CATEGORIA], p = ['cat.precio.administrar']) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(PoliticasDeSucursal);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${API}/cat/listas-precio?pagina=1&tamano=200`).flush(pagina([LISTA]));
  ctl.expectOne(`${API}/cat/categorias?pagina=1&tamano=200`).flush(pagina([CAT]));
  await asentar(f);
  ctl.expectOne(`${POL}?pagina=1&tamano=50`).flush(pagina(lista));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type Montado = Awaited<ReturnType<typeof montar>>;

async function guardar(m: Montado) {
  (panel().querySelector('button[type="submit"]') as HTMLButtonElement).click();
  await asentar(m.f);
}

async function editarPrimera(m: Montado) {
  (m.el.querySelector('[data-editar]') as HTMLElement).click();
  await asentar(m.f);
}

describe('Política por sucursal (IT-600; SPEC-CAT-002 §5 y §9; US-CAT-011a)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista por lista y categoría, con mínimo, máximo y estado', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Lista ficticia');
    expect(t).toContain('Toda la lista');
    expect(t).toContain('Categoría ficticia');
    expect(t).toContain('-10 %');
    expect(t).toContain('2.5 %');
    expect(t).toContain('Activa');
    expect(t).toContain('Inactiva');
  });

  it('sin cat.precio.administrar no se ve, no se pide nada y no hay «Nueva política»', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('cat.precio.consultar'));
    const f = TestBed.createComponent(PoliticasDeSucursal);
    f.detectChanges();
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('No tienes permiso');
    expect(boton(el, 'Nueva política')).toBeNull();
    ctl.expectNone((r) => r.url.startsWith(POL));
  });

  it('D3: un 403 al listar se explica como «alcance de toda la empresa»', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('cat.precio.administrar'));
    const f = TestBed.createComponent(PoliticasDeSucursal);
    f.detectChanges();
    await asentar(f);
    ctl
      .match(() => true)
      .forEach((q) => {
        if (q.request.url.startsWith(POL))
          q.flush({ codigo: 'core.sin_permiso' }, { status: 403, statusText: 'x' });
        else q.flush(pagina([]));
      });
    await asentar(f);
    for (const q of ctl.match((r) => r.url.startsWith(POL)))
      q.flush({ codigo: 'core.sin_permiso' }, { status: 403, statusText: 'x' });
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('[data-error]')?.textContent).toContain(
      'alcance de toda la empresa',
    );
  });

  it('alta: comprueba que no exista y manda el cuerpo exacto, sin version', async () => {
    const m = await montar([]);
    boton(m.el, 'Nueva política')?.click();
    await asentar(m.f);
    const form = ng(panel().querySelector('app-politica-sucursal-formulario') as Element);
    form['listaPrecioId'].set('lista-a');
    form['categoriaId'].set('cat-1');
    escribir(campoPorEtiqueta(panel(), 'Variación mínima (%)'), '-7.5');
    escribir(campoPorEtiqueta(panel(), 'Variación máxima (%)'), '4.25');
    await asentar(m.f);
    await guardar(m);
    m.ctl.expectOne(`${POL}?pagina=1&tamano=200&listaPrecioId=lista-a`).flush(pagina([DE_LISTA]));
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === POL && r.method === 'PUT');
    expect(q.request.body).toEqual({
      listaPrecioId: 'lista-a',
      categoriaId: 'cat-1',
      variacionMinPct: -7.5,
      variacionMaxPct: 4.25,
      activa: true,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...DE_CATEGORIA, variacionMinPct: -7.5, variacionMaxPct: 4.25 });
    await asentar(m.f);
    // Se relee la lista al cerrar.
    m.ctl.expectOne(`${POL}?pagina=1&tamano=50`).flush(pagina([DE_LISTA, DE_CATEGORIA]));
  });

  it('valida: mínimo mayor que máximo y «1,5» no se aceptan', async () => {
    const m = await montar([]);
    boton(m.el, 'Nueva política')?.click();
    await asentar(m.f);
    ng(panel().querySelector('app-politica-sucursal-formulario') as Element)['listaPrecioId'].set(
      'lista-a',
    );
    escribir(campoPorEtiqueta(panel(), 'Variación mínima (%)'), '6');
    escribir(campoPorEtiqueta(panel(), 'Variación máxima (%)'), '1,5');
    await asentar(m.f);
    await guardar(m);
    expect(panel().textContent).toContain('punto decimal');
    escribir(campoPorEtiqueta(panel(), 'Variación máxima (%)'), '5.9999');
    await asentar(m.f);
    await guardar(m);
    expect(panel().textContent).toContain('no puede pasar de la máxima');
    m.ctl.expectNone((r) => r.url === POL);
  });

  it('editar: solo lo que cambió, la llave (lista, categoría) y SIEMPRE version', async () => {
    const m = await montar();
    await editarPrimera(m);
    escribir(campoPorEtiqueta(panel(), 'Variación máxima (%)'), '6.5');
    await asentar(m.f);
    await guardar(m);
    const q = m.ctl.expectOne(POL);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ listaPrecioId: 'lista-a', variacionMaxPct: 6.5, version: 3 });
    q.flush({ ...DE_LISTA, variacionMaxPct: 6.5, version: 4 });
    await asentar(m.f);
    m.ctl.expectOne(`${POL}?pagina=1&tamano=50`).flush(pagina([DE_LISTA]));
  });

  it('editar sin cambios no envía nada', async () => {
    const m = await montar();
    await editarPrimera(m);
    await guardar(m);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('No hay cambios');
    m.ctl.expectNone(POL);
  });

  it('409 core.version_obsoleta: relee la política, la muestra y no reenvía; el siguiente PUT lleva la versión nueva', async () => {
    const m = await montar();
    await editarPrimera(m);
    escribir(campoPorEtiqueta(panel(), 'Variación máxima (%)'), '6.5');
    await asentar(m.f);
    await guardar(m);
    m.ctl
      .expectOne(POL)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl
      .expectOne(`${POL}?pagina=1&tamano=200&listaPrecioId=lista-a`)
      .flush(pagina([{ ...DE_LISTA, variacionMinPct: -8, version: 5 }]));
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('Otra persona');
    expect(panel().querySelector('[data-error]')?.textContent).toContain('-8 %');
    m.ctl.expectNone((r) => r.url === POL && r.method === 'PUT');
    await guardar(m);
    const q = m.ctl.expectOne((r) => r.url === POL && r.method === 'PUT');
    expect(q.request.body).toEqual({
      listaPrecioId: 'lista-a',
      variacionMinPct: -10,
      variacionMaxPct: 6.5,
      version: 5,
    });
  });

  it('D4: 409 syn.dato.lo_administra_el_central se muestra en español', async () => {
    const m = await montar();
    await editarPrimera(m);
    escribir(campoPorEtiqueta(panel(), 'Variación mínima (%)'), '-9');
    await asentar(m.f);
    await guardar(m);
    m.ctl
      .expectOne(POL)
      .flush({ codigo: 'syn.dato.lo_administra_el_central' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('oficina central');
  });

  it('axe: la lista y el panel de edición', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await editarPrimera(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

/** La instancia del componente de un elemento (herramienta de depuración de Angular, solo en pruebas). */
function ng(e: Element): Record<string, { set(v: unknown): void }> {
  const g = (globalThis as unknown as { ng: { getComponent(e: Element): unknown } }).ng;
  return g.getComponent(e) as Record<string, { set(v: unknown): void }>;
}

describe('IT-810: el foco vuelve a quien abrió el panel aunque la lista se relea', () => {
  afterEach(() => limpiar());
  const pulsarEsc = () =>
    (document.activeElement ?? document.body).dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );

  it('IT-810 editar desde la fila: con la relectura en vuelo el botón sigue y tiene el foco', async () => {
    const m = await montar();
    const abridor = m.el.querySelector('[data-editar]') as HTMLElement;
    abridor.focus();
    abridor.click();
    await asentar(m.f);
    pulsarEsc();
    await asentar(m.f);
    const relectura = m.ctl.expectOne(`${POL}?pagina=1&tamano=50`);
    expect(abridor.isConnected, 'con la relectura en vuelo, el botón de la fila ya no está').toBe(
      true,
    );
    expect(document.activeElement, 'con la relectura en vuelo, el foco no está en el botón').toBe(
      abridor,
    );
    relectura.flush(pagina([DE_LISTA, DE_CATEGORIA]));
    await asentar(m.f);
    expect(document.activeElement, 'tras la relectura, el foco no está en el botón').toBe(abridor);
    m.ctl.verify();
  });
});

describe('IT-810 (b): al cambiar de lista, la tabla queda sin las filas anteriores mientras carga', () => {
  afterEach(() => limpiar());
  it('IT-810 (b) políticas: otra lista pide su consulta y las filas anteriores no se quedan', async () => {
    const m = await montar();
    (m.f.componentInstance as unknown as { cambiarLista(v: string | null): void }).cambiarLista(
      'lista-a',
    );
    await asentar(m.f);
    const pedida = m.ctl.expectOne(`${POL}?pagina=1&tamano=50&listaPrecioId=lista-a`);
    expect(
      m.el.querySelector('[data-editar]'),
      'con otra lista en vuelo, la fila anterior sigue',
    ).toBeNull();
    pedida.flush(pagina([]));
    await asentar(m.f);
    m.ctl.verify();
  });
});
