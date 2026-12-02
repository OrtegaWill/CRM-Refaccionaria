import { TestBed } from '@angular/core/testing';
import { ListaDePrecios } from '@nucleo/catalogo';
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
import { Listas } from './listas';

const L = `${API}/cat/listas-precio`;
const LISTA: ListaDePrecios = {
  id: 'l-1',
  clave: 'MOS',
  nombre: 'Lista de prueba',
  descripcion: null,
  monedaId: 'mxn',
  impuestoIncluido: true,
  activa: true,
  version: 2,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(p = ['cat.precio.consultar', 'cat.precio.administrar']) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Listas);
  f.detectChanges();
  ctl.expectOne(`${L}?pagina=1&tamano=50`).flush(pagina([LISTA]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function abrir(m: Awaited<ReturnType<typeof montar>>, texto: string) {
  boton(m.el, texto)?.click();
  await asentar(m.f);
  m.ctl
    .expectOne(`${API}/core/catalogos/monedas?pagina=1&tamano=200&activo=true`)
    .flush(
      pagina([{ id: 'mxn', clave: 'MXN', descripcion: 'Peso mexicano', activo: true, version: 1 }]),
    );
  await asentar(m.f);
}

describe('Listas de precios (IT-024; SPEC-CAT-001 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las listas con su forma de impuesto; sin administrar no hay alta', async () => {
    const m = await montar(['cat.precio.consultar']);
    expect(m.el.textContent).toContain('Lista de prueba');
    expect(m.el.textContent).toContain('Incluido');
    expect(boton(m.el, 'Nueva lista')).toBeNull();
  });

  it('alta: clave y nombre obligatorios; el cuerpo lleva moneda e impuestoIncluido, sin empresa', async () => {
    const m = await montar();
    await abrir(m, 'Nueva lista');
    boton(panel(), 'Crear lista')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Escribe la clave');
    m.ctl.expectNone(L);
    escribir(campoPorEtiqueta(panel(), 'Clave'), 'ESP');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Especial');
    (panel().querySelector('[data-impuesto]') as HTMLInputElement).click();
    await asentar(m.f);
    boton(panel(), 'Crear lista')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(L);
    expect(q.request.body).toEqual({
      clave: 'ESP',
      nombre: 'Especial',
      monedaId: 'mxn',
      impuestoIncluido: true,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('IT-029: una lista nueva propone el valor de la empresa y lo manda', async () => {
    const m = await montar([
      'cat.precio.consultar',
      'cat.precio.administrar',
      'core.sucursal.administrar',
    ]);
    boton(m.el, 'Nueva lista')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/core/catalogos/monedas?pagina=1&tamano=200&activo=true`)
      .flush(pagina([{ id: 'mxn', clave: 'MXN', descripcion: 'Peso', activo: true, version: 1 }]));
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/core/empresas`)
      .flush(pagina([{ id: 'e-1', razonSocial: 'Empresa de prueba', preciosConImpuesto: true }]));
    await asentar(m.f);
    expect((panel().querySelector('[data-impuesto]') as HTMLInputElement).checked).toBe(true);
    expect(panel().querySelector('[data-propuesta]')?.textContent).toContain('incluyen impuesto');
    escribir(campoPorEtiqueta(panel(), 'Clave'), 'NUE');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Nueva');
    boton(panel(), 'Crear lista')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(L).request.body).toEqual({
      clave: 'NUE',
      nombre: 'Nueva',
      monedaId: 'mxn',
      impuestoIncluido: true,
    });
  });

  it('IT-029: sin poder leer la empresa y sin tocarlo, impuestoIncluido no viaja (la empresa decide)', async () => {
    const m = await montar();
    await abrir(m, 'Nueva lista');
    m.ctl.expectNone(`${API}/core/empresas`);
    expect(panel().querySelector('[data-propuesta]')?.textContent).toContain(
      'primera configuración',
    );
    escribir(campoPorEtiqueta(panel(), 'Clave'), 'NUE');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Nueva');
    boton(panel(), 'Crear lista')?.click();
    await asentar(m.f);
    const body = m.ctl.expectOne(L).request.body;
    expect(body).toEqual({ clave: 'NUE', nombre: 'Nueva', monedaId: 'mxn' });
    expect('impuestoIncluido' in body).toBe(false);
  });

  it('IT-029: cambiar si incluye impuesto en una lista con precios avisa y pide confirmar', async () => {
    const m = await montar();
    await abrir(m, 'Editar la lista Lista de prueba');
    (panel().querySelector('[data-impuesto]') as HTMLInputElement).click();
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/cat/precios?pagina=1&tamano=1&listaPrecioId=l-1`)
      .flush({ datos: [], pagina: 1, tamano: 1, total: 7 });
    await asentar(m.f);
    const dialogo = document.querySelector('.ui-dialogo') as HTMLElement;
    expect(dialogo.textContent).toContain('afecta a toda la lista');
    // Cancelar: no se guarda nada.
    boton(dialogo, 'Cancelar')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${L}/l-1`);
    // Confirmar: se guarda.
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/cat/precios?pagina=1&tamano=1&listaPrecioId=l-1`)
      .flush({ datos: [], pagina: 1, tamano: 1, total: 7 });
    await asentar(m.f);
    boton(document.querySelector('.ui-dialogo') as HTMLElement, 'Cambiar')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${L}/l-1`).request.body).toEqual({
      impuestoIncluido: false,
      version: 2,
    });
  });

  it('IT-029: sin precios en la lista, cambiarlo no pregunta', async () => {
    const m = await montar();
    await abrir(m, 'Editar la lista Lista de prueba');
    (panel().querySelector('[data-impuesto]') as HTMLInputElement).click();
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/cat/precios?pagina=1&tamano=1&listaPrecioId=l-1`)
      .flush({ datos: [], pagina: 1, tamano: 1, total: 0 });
    await asentar(m.f);
    expect(document.querySelector('.ui-dialogo')).toBeNull();
    expect(m.ctl.expectOne(`${L}/l-1`).request.body).toEqual({
      impuestoIncluido: false,
      version: 2,
    });
  });

  it('edición: la clave no se edita; desactivar manda activa:false con version', async () => {
    const m = await montar();
    await abrir(m, 'Editar la lista Lista de prueba');
    expect(campoPorEtiqueta(panel(), 'Clave')?.disabled).toBe(true);
    (panel().querySelector('[data-activa]') as HTMLInputElement).click();
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${L}/l-1`).request.body).toEqual({ activa: false, version: 2 });
  });

  it('una clave repetida (422) se explica', async () => {
    const m = await montar();
    await abrir(m, 'Nueva lista');
    escribir(campoPorEtiqueta(panel(), 'Clave'), 'MOS');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Otra');
    boton(panel(), 'Crear lista')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(L)
      .flush({ codigo: 'cat.lista.clave_repetida' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('Ya existe una lista');
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrir(m, 'Nueva lista');
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
