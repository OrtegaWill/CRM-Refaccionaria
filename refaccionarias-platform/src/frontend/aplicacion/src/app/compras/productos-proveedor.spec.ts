import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  componenteDe,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { COM } from './datos-de-prueba';
import { elegirOpcion } from '../../pruebas/inv';
import { ProductosProveedor } from './productos-proveedor';

const BASE = `${COM}/productos-proveedor`;
const LISTA = `${BASE}?pagina=1&tamano=50`;
const FILA = {
  id: 'pp-1',
  proveedorId: 'pv-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  codigoProveedor: 'EXT-1',
  esPrincipal: false,
  activo: true,
  ultimoCosto: 12.3456,
  version: 3,
};
const TODOS = ['com.compra.registrar', 'ter.tercero.consultar', 'cat.producto.consultar'];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

describe('Productos por proveedor (IT-116; SPEC-COM-001 §5.1, FR-COM-001)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p: string[] = TODOS, filas: object[] = [FILA]) {
    const ctl = configurar();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(ProductosProveedor);
    f.detectChanges();
    if (p.includes('com.compra.registrar')) ctl.expectOne(LISTA).flush(pagina(filas));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  async function editar(m: Awaited<ReturnType<typeof montar>>) {
    boton(m.el, 'Editar Concepto de prueba uno')?.click();
    await asentar(m.f);
  }

  const guardar = async (m: Awaited<ReturnType<typeof montar>>, texto = 'Guardar cambios') => {
    boton(panel(), texto)?.click();
    await asentar(m.f);
  };

  it('FR-COM-001: lista proveedor, producto, código y estado; sin cat.costo.consultar no hay columna de costo', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Proveedor de prueba');
    expect(t).toContain('COD-001 · Concepto de prueba uno');
    expect(t).toContain('EXT-1');
    expect(t).toContain('Activo');
    expect(t).not.toContain('Último costo');
    expect(t).not.toContain('12.3456');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('con cat.costo.consultar muestra el último costo con cuatro decimales', async () => {
    const m = await montar([...TODOS, 'cat.costo.consultar']);
    expect(m.el.textContent).toContain('$12.3456');
  });

  it('sin com.compra.registrar no pide nada y lo dice', async () => {
    const m = await montar(['cat.costo.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para ver los productos por proveedor');
    m.ctl.expectNone((r) => r.url.startsWith(BASE));
  });

  it('sin permiso de consultar proveedores o productos no se ofrece el alta', async () => {
    const m = await montar(['com.compra.registrar']);
    expect(boton(m.el, 'Agregar producto')).toBeNull();
    expect(m.el.querySelector('app-selector-tercero')).toBeNull();
    expect(m.el.querySelector('app-selector-concepto')).toBeNull();
  });

  it('error de la lista: se dice como error, no como vacío', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(ProductosProveedor);
    f.detectChanges();
    ctl.expectOne(LISTA).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-error]')).not.toBeNull();
    expect(f.nativeElement.textContent).not.toContain('No hay productos por proveedor');
  });

  it('alta: pide proveedor y producto; cuerpo exacto con Idempotency-Key; error de código repetido en su campo', async () => {
    const m = await montar();
    boton(m.el, 'Agregar producto')?.click();
    await asentar(m.f);
    await guardar(m, 'Agregar');
    expect(panel().textContent).toContain('Elige el proveedor');
    expect(panel().textContent).toContain('Elige el producto');
    m.ctl.expectNone(BASE);
    const c = componenteDe<{
      proveedorId: { set(v: string): void };
      conceptoId: { set(v: string): void };
    }>(panel().querySelector('app-producto-proveedor-formulario') as Element);
    c.proveedorId.set('pv-1');
    c.conceptoId.set('c-2');
    escribir(campoPorEtiqueta(panel(), 'Código del proveedor'), ' EXT-9 ');
    await asentar(m.f);
    expect(await violacionesAxe(panel())).toEqual([]);
    await guardar(m, 'Agregar');
    const q = m.ctl.expectOne(BASE);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      proveedorId: 'pv-1',
      conceptoId: 'c-2',
      codigoProveedor: 'EXT-9',
      esPrincipal: false,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'com.producto_proveedor.codigo_repetido' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().textContent).toContain('Ese código de proveedor ya lo usa otro producto');
  });

  it('edición: solo lo que cambió y version; vaciar el código va como null', async () => {
    const m = await montar();
    await editar(m);
    escribir(campoPorEtiqueta(panel(), 'Código del proveedor'), '');
    (panel().querySelector('[data-activo]') as HTMLInputElement).click();
    await guardar(m);
    const q = m.ctl.expectOne(`${BASE}/pp-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ codigoProveedor: null, activo: false, version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...FILA, version: 4 });
    await asentar(m.f);
    m.ctl.expectOne(LISTA).flush(pagina([FILA]));
  });

  it('sin cambios no manda nada', async () => {
    const m = await montar();
    await editar(m);
    await guardar(m);
    expect(panel().textContent).toContain('No hay cambios que guardar');
    m.ctl.expectNone(`${BASE}/pp-1`);
  });

  it('respuesta perdida: congela la captura y repite el mismo cuerpo con la misma clave, aun tras un 401 o 403', async () => {
    const m = await montar();
    await editar(m);
    (panel().querySelector('[data-principal]') as HTMLInputElement).click();
    await guardar(m);
    const primero = m.ctl.expectOne(`${BASE}/pp-1`);
    const clave = primero.request.headers.get('Idempotency-Key');
    primero.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(panel().querySelector('[data-incierto]')).not.toBeNull();
    expect((panel().querySelector('fieldset') as HTMLFieldSetElement).disabled).toBe(true);
    await guardar(m, 'Reintentar');
    const segundo = m.ctl.expectOne(`${BASE}/pp-1`);
    segundo.flush({ codigo: 'core.permiso.denegado' }, { status: 403, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-incierto]')).not.toBeNull();
    await guardar(m, 'Reintentar');
    const tercero = m.ctl.expectOne(`${BASE}/pp-1`);
    expect(tercero.request.body).toEqual({ esPrincipal: true, version: 3 });
    expect(tercero.request.headers.get('Idempotency-Key')).toBe(clave);
    tercero.flush({ ...FILA, esPrincipal: true, version: 4 });
    await asentar(m.f);
    m.ctl.expectOne(LISTA).flush(pagina([FILA]));
  });

  it('un reintento congelado que termina en 422 libera la captura y el siguiente envío usa clave nueva', async () => {
    const m = await montar();
    await editar(m);
    (panel().querySelector('[data-principal]') as HTMLInputElement).click();
    await guardar(m);
    const primero = m.ctl.expectOne(`${BASE}/pp-1`);
    const clave = primero.request.headers.get('Idempotency-Key');
    primero.error(new ProgressEvent('error'));
    await asentar(m.f);
    await guardar(m, 'Reintentar');
    m.ctl
      .expectOne(`${BASE}/pp-1`)
      .flush({ codigo: 'core.datos_invalidos' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-incierto]')).toBeNull();
    await guardar(m);
    const otro = m.ctl.expectOne(`${BASE}/pp-1`);
    expect(otro.request.headers.get('Idempotency-Key')).not.toBe(clave);
  });

  it('los filtros viajan como proveedorId, conceptoId, q y activo', async () => {
    const m = await montar();
    const c = m.f.componentInstance as unknown as Record<
      'proveedorId' | 'conceptoId' | 'texto' | 'estado',
      { set(v: string): void }
    >;
    c.proveedorId.set('pv-1');
    c.conceptoId.set('c-1');
    c.texto.set(' EXT ');
    c.estado.set('false');
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === BASE);
    expect(q.request.params.get('proveedorId')).toBe('pv-1');
    expect(q.request.params.get('conceptoId')).toBe('c-1');
    expect(q.request.params.get('q')).toBe('EXT');
    expect(q.request.params.get('activo')).toBe('false');
    q.flush(pagina([]));
  });

  it('diseño 2026-12: el producto elegido se quita con «Todos los productos» y la lista vuelve sin filtro', async () => {
    const m = await montar();
    const c = m.f.componentInstance as unknown as Record<'conceptoId', { set(v: string): void }>;
    c.conceptoId.set('c-1');
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === BASE && r.params.get('conceptoId') === 'c-1')
      .flush(pagina([]));
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Producto', 'Todos los productos');
    const q = m.ctl.expectOne((r) => r.url === BASE);
    expect(q.request.params.has('conceptoId')).toBe(false);
    q.flush(pagina([]));
  });

  it('409 de versión: vuelve a leer, conserva lo capturado, avisa del choque y envía sobre la versión nueva', async () => {
    const m = await montar();
    await editar(m);
    escribir(campoPorEtiqueta(panel(), 'Código del proveedor'), 'MIO');
    await guardar(m);
    m.ctl
      .expectOne(`${BASE}/pp-1`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    const g = m.ctl.expectOne(`${BASE}/pp-1`);
    expect(g.request.method).toBe('GET');
    g.flush({ ...FILA, codigoProveedor: 'AJENO', activo: false, version: 4 });
    await asentar(m.f);
    expect(panel().querySelector('[data-releido]')?.textContent).toContain(
      'el código del proveedor',
    );
    expect(campoPorEtiqueta(panel(), 'Código del proveedor')?.value).toBe('MIO');
    expect((panel().querySelector('[data-activo]') as HTMLInputElement).checked).toBe(false);
    m.ctl.expectNone(`${BASE}/pp-1`);
    await guardar(m);
    const q = m.ctl.expectOne(`${BASE}/pp-1`);
    expect(q.request.body).toEqual({ codigoProveedor: 'MIO', version: 4 });
  });

  it('teclado: Escape cierra el panel y el foco vuelve al botón que lo abrió', async () => {
    const m = await montar();
    const b = boton(m.el, 'Editar Concepto de prueba uno') as HTMLButtonElement;
    b.focus();
    b.click();
    await asentar(m.f);
    expect(panel().contains(document.activeElement)).toBe(true);
    document.activeElement?.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }),
    );
    await asentar(m.f);
    expect(panel()).toBeNull();
    expect(document.activeElement).toBe(b);
  });
});
