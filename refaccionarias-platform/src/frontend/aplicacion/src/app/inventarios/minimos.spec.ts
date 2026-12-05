import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { CONCEPTO_A, INV, elegirOpcion, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Minimos } from './minimos';

const URL = `${INV}/productos-almacen?pagina=1&tamano=50`;
const REGISTRO = {
  conceptoId: 'c-1',
  almacenId: 'al-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  minimo: 2,
  maximo: null,
  puntoReorden: 4,
  ubicacionId: null,
  version: 7,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(p = ['inv.movimiento.registrar'], filas: object[] = [REGISTRO]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Minimos);
  f.detectChanges();
  responderAlmacenes(ctl);
  if (p.includes('inv.movimiento.registrar')) ctl.expectOne(URL).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Mínimos, puntos de reorden y máximos (IT-030; SPEC-INV-002 §5.1, FR-INV-015)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lo que el negocio no definió se dice «Sin definir»; no se inventa ningún umbral', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Sin definir');
    expect(m.el.textContent).toContain('COD-001 · Concepto de prueba uno');
  });

  it('sin registros invita a definir el primero sin proponer valores', async () => {
    const m = await montar(undefined, []);
    expect(m.el.textContent).toContain('Todavía no hay mínimos ni máximos definidos');
  });

  it('edición: manda solo lo que cambió, la version, y vaciar manda null', async () => {
    const m = await montar();
    boton(m.el, 'Editar umbrales de COD-001')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Máximo'), '10');
    escribir(campoPorEtiqueta(panel(), 'Mínimo'), '');
    boton(panel(), 'Guardar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/productos-almacen`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({
      conceptoId: 'c-1',
      almacenId: 'al-1',
      minimo: null,
      maximo: 10,
      version: 7,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('el orden mínimo ≤ reorden ≤ máximo se vigila antes de enviar; un valor mal escrito también', async () => {
    const m = await montar();
    boton(m.el, 'Editar umbrales de COD-001')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Máximo'), '3');
    boton(panel(), 'Guardar')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('en ese orden');
    escribir(campoPorEtiqueta(panel(), 'Mínimo'), '-1');
    boton(panel(), 'Guardar')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('de cero en adelante');
    m.ctl.expectNone(`${INV}/productos-almacen`);
  });

  it('un rango inválido que el servidor rechaza se dice con su texto', async () => {
    const m = await montar();
    boton(m.el, 'Editar umbrales de COD-001')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Máximo'), '10');
    boton(panel(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/productos-almacen`)
      .flush({ codigo: 'inv.producto_almacen.rango_invalido' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('en ese orden');
  });

  it('revisión 1: un umbral con coma no se acepta', async () => {
    const m = await montar();
    boton(m.el, 'Editar umbrales de COD-001')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Máximo'), '1,000');
    boton(panel(), 'Guardar')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('punto decimal y sin separador de miles');
    m.ctl.expectNone(`${INV}/productos-almacen`);
  });

  it('revisión 2: el orden mínimo ≤ reorden ≤ máximo se compara en decimales', async () => {
    const m = await montar(undefined, [
      { ...REGISTRO, minimo: 0.1, puntoReorden: 0.2, maximo: null },
    ]);
    boton(m.el, 'Editar umbrales de COD-001')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Máximo'), '0.3');
    boton(panel(), 'Guardar')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/productos-almacen`).request.body).toEqual({
      conceptoId: 'c-1',
      almacenId: 'al-1',
      maximo: 0.3,
      version: 7,
    });
  });

  it('revisión 3: un 409 relee los umbrales, muestra los nuevos, conserva lo escrito y no reenvía solo', async () => {
    const m = await montar();
    boton(m.el, 'Editar umbrales de COD-001')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Máximo'), '10');
    boton(panel(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/productos-almacen`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/productos-almacen?pagina=1&tamano=1&conceptoId=c-1&almacenId=al-1`)
      .flush(pagina([{ ...REGISTRO, minimo: 3, version: 8 }], 1));
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'Otra persona cambió estos umbrales',
    );
    expect(panel().querySelector('[data-ahora]')?.textContent).toContain('mínimo 3');
    expect(campoPorEtiqueta(panel(), 'Máximo')?.value).toBe('10');
    m.ctl.expectNone(`${INV}/productos-almacen`);
    boton(panel(), 'Guardar')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/productos-almacen`).request.body).toEqual({
      conceptoId: 'c-1',
      almacenId: 'al-1',
      minimo: 2,
      maximo: 10,
      version: 8,
    });
  });

  const vigenteDe = (c: string) =>
    `${INV}/productos-almacen?pagina=1&tamano=1&conceptoId=${c}&almacenId=al-1`;

  /** Alta: se busca en el catálogo y se eligen producto y almacén como lo haría la persona. */
  async function alta() {
    const m = await montar(['inv.movimiento.registrar', 'cat.producto.consultar']);
    const esperar = () => asentar(m.f);
    boton(m.el, 'Definir umbrales')?.click();
    await esperar();
    escribir(panel().querySelector('app-selector-concepto ui-busqueda input'), 'COD');
    await new Promise((r) => setTimeout(r, 400));
    await esperar();
    m.ctl
      .expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=COD`)
      .flush(pagina([CONCEPTO_A, { ...CONCEPTO_A, id: 'c-2', codigo: 'COD-002' }], 20));
    await esperar();
    const producto = () => panel().querySelector('app-selector-concepto') as HTMLElement;
    const elegir = (codigo: string) => elegirOpcion(esperar, producto(), 'Producto', codigo);
    await elegirOpcion(esperar, panel(), 'Almacén', 'AL1');
    return { ...m, elegir };
  }
  const campo = (e: string) => campoPorEtiqueta(panel(), e) as HTMLInputElement;
  const guardar = () => panel().querySelector('button[type="submit"]') as HTMLButtonElement;

  it('D1: hasta que llega el vigente no se escribe ni se guarda; así nada escrito se pisa', async () => {
    const m = await alta();
    await m.elegir('COD-001');
    expect(campo('Mínimo').disabled).toBe(true);
    expect(guardar().disabled).toBe(true);
    m.ctl.expectOne(vigenteDe('c-1')).flush(pagina([REGISTRO], 1));
    await asentar(m.f);
    expect(campo('Mínimo').disabled).toBe(false);
    expect(campo('Mínimo').value).toBe('2');
  });

  it('D1: al cambiar de producto, un fallo avisa, no deja lo del anterior ni deja guardar, y se reintenta', async () => {
    const m = await alta();
    await m.elegir('COD-001');
    m.ctl.expectOne(vigenteDe('c-1')).flush(pagina([REGISTRO], 1));
    await asentar(m.f);
    await m.elegir('COD-002');
    m.ctl.expectOne(vigenteDe('c-2')).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error-vigente]')).not.toBeNull();
    expect(campo('Mínimo').value).toBe('');
    expect(guardar().disabled).toBe(true);
    (panel().querySelector('[data-reintentar-vigente]') as HTMLButtonElement).click();
    await asentar(m.f);
    m.ctl.expectOne(vigenteDe('c-2')).flush(pagina([], 1));
    await asentar(m.f);
    escribir(campo('Mínimo'), '1');
    guardar().click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/productos-almacen`).request.body).toEqual({
      conceptoId: 'c-2',
      almacenId: 'al-1',
      minimo: 1,
    });
  });

  it('sin inv.movimiento.registrar no se pide nada; un error al listar se dice como error', async () => {
    const s = await montar([]);
    expect(s.el.textContent).toContain('No tienes permiso');
    s.ctl.expectNone((r) => r.url.startsWith(`${INV}/productos-almacen`));
    limpiar();
    TestBed.resetTestingModule();
    const ctl = configurar();
    await conSesion(ctl, permisos('inv.movimiento.registrar'));
    const f = TestBed.createComponent(Minimos);
    f.detectChanges();
    responderAlmacenes(ctl);
    ctl.expectOne(URL).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('[data-error]')).not.toBeNull();
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
