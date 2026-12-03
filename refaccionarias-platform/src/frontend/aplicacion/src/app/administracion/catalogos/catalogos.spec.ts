import { TestBed } from '@angular/core/testing';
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
} from '../../../pruebas/aplicacion';
import { Catalogos } from './catalogos';

const BASE = `${API}/core/catalogos`;
const MXN = { id: 'm-1', clave: 'MXN', descripcion: 'Peso mexicano', activo: true, version: 2 };
const pag = (datos: object[]) => ({ datos, pagina: 1, tamano: 50, total: datos.length });
const ficha = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar() {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(ctl, [{ permiso: 'core.parametro.editar', limite: null }]);
  const f = TestBed.createComponent(Catalogos);
  f.detectChanges();
  ctl.expectOne(`${BASE}/monedas?pagina=1&tamano=50`).flush(pag([MXN]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Catálogos generales (IT-020, alcance 6; SPEC-CORE-002 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('criterio 5: lista monedas con paginación y cambia de catálogo con su ruta', async () => {
    const { f, ctl, el } = await montar();
    expect(el.textContent).toContain('Peso mexicano');
    Array.from(el.querySelectorAll<HTMLElement>('[role="radio"]'))
      .find((r) => r.textContent?.includes('Motivos'))
      ?.click();
    await asentar(f);
    ctl.expectOne(`${BASE}/motivos?pagina=1&tamano=50`).flush(
      pag([
        {
          id: 'x',
          clave: 'DEV',
          descripcion: 'Devolución',
          activo: true,
          version: 1,
          tipo: 'inventario',
        },
      ]),
    );
    await asentar(f);
    expect(el.textContent).toContain('inventario');
  });

  it('el filtro de activos manda ?activo=true', async () => {
    const { f, ctl, el } = await montar();
    Array.from(el.querySelectorAll<HTMLElement>('[role="radio"]'))
      .find((r) => r.textContent?.includes('Activos'))
      ?.click();
    await asentar(f);
    ctl.expectOne(`${BASE}/monedas?pagina=1&tamano=50&activo=true`).flush(pag([]));
  });

  it('alta: POST 201 con clave y descripción, Idempotency-Key, y se cierra', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Nuevo elemento')?.click();
    await asentar(f);
    escribir(campoPorEtiqueta(ficha(), 'Clave'), 'USD');
    escribir(campoPorEtiqueta(ficha(), 'Descripción'), 'Dólar');
    boton(ficha(), 'Crear elemento')?.click();
    await asentar(f);
    const q = ctl.expectOne(`${BASE}/monedas`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ clave: 'USD', descripcion: 'Dólar' });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...MXN, id: 'm-2', clave: 'USD' }, { status: 201, statusText: 'Created' });
    await asentar(f);
    expect(ficha()).toBeNull();
    ctl.expectOne(`${BASE}/monedas?pagina=1&tamano=50`).flush(pag([MXN]));
  });

  it('clave repetida (422): mensaje claro y el panel sigue abierto', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Nuevo elemento')?.click();
    await asentar(f);
    escribir(campoPorEtiqueta(ficha(), 'Clave'), 'MXN');
    escribir(campoPorEtiqueta(ficha(), 'Descripción'), 'Otra');
    boton(ficha(), 'Crear elemento')?.click();
    await asentar(f);
    ctl
      .expectOne(`${BASE}/monedas`)
      .flush({ codigo: 'core.catalogo.clave_repetida' }, { status: 422, statusText: 'x' });
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain(
      'Ya existe un elemento con esa clave',
    );
  });

  it('edición: PUT con version; desactivar pide confirmación y manda activo:false', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Editar MXN')?.click();
    await asentar(f);
    escribir(campoPorEtiqueta(ficha(), 'Descripción'), 'Peso');
    boton(ficha(), 'Guardar cambios')?.click();
    await asentar(f);
    const q = ctl.expectOne(`${BASE}/monedas/m-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ clave: 'MXN', descripcion: 'Peso', activo: true, version: 2 });
    q.flush({ ...MXN, descripcion: 'Peso', version: 3 });
    await asentar(f);
    boton(ficha(), 'Desactivar')?.click();
    await asentar(f);
    boton(document.querySelector('[role="alertdialog"]') as HTMLElement, 'Desactivar')?.click();
    await asentar(f);
    const d = ctl.expectOne(`${BASE}/monedas/m-1`);
    expect(d.request.body).toEqual({
      clave: 'MXN',
      descripcion: 'Peso',
      activo: false,
      version: 3,
    });
    d.flush({ ...MXN, activo: false, version: 4 });
    await asentar(f);
    expect(ficha().querySelector('[data-inactivo]')).not.toBeNull();
    expect(boton(ficha(), 'Reactivar')).not.toBeNull();
  });

  it('desactivar algo en uso (422 en_uso) explica por qué y no cambia nada', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Editar MXN')?.click();
    await asentar(f);
    boton(ficha(), 'Desactivar')?.click();
    await asentar(f);
    boton(document.querySelector('[role="alertdialog"]') as HTMLElement, 'Desactivar')?.click();
    await asentar(f);
    ctl
      .expectOne(`${BASE}/monedas/m-1`)
      .flush({ codigo: 'core.catalogo.en_uso' }, { status: 422, statusText: 'x' });
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('ya se usa');
    expect(boton(ficha(), 'Desactivar')).not.toBeNull();
  });

  it('DEC-173: desactivar el efectivo con turnos de caja abiertos explica por qué y no cambia nada', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Editar MXN')?.click();
    await asentar(f);
    boton(ficha(), 'Desactivar')?.click();
    await asentar(f);
    boton(document.querySelector('[role="alertdialog"]') as HTMLElement, 'Desactivar')?.click();
    await asentar(f);
    ctl
      .expectOne(`${BASE}/monedas/m-1`)
      .flush(
        { codigo: 'core.catalogo.efectivo_con_turnos_abiertos' },
        { status: 422, statusText: 'x' },
      );
    await asentar(f);
    expect(ficha().querySelector('[data-error]')?.textContent).toContain('turnos de caja abiertos');
    expect(boton(ficha(), 'Desactivar')).not.toBeNull();
  });

  it('DEC-175: guardar un cambio que altera el efectivo vigente explica por qué, sin hablar solo de desactivar', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Editar MXN')?.click();
    await asentar(f);
    boton(ficha(), 'Guardar cambios')?.click();
    await asentar(f);
    ctl
      .expectOne(`${BASE}/monedas/m-1`)
      .flush(
        { codigo: 'core.catalogo.efectivo_con_turnos_abiertos' },
        { status: 422, statusText: 'x' },
      );
    await asentar(f);
    const texto = ficha().querySelector('[data-error]')?.textContent ?? '';
    expect(texto).toContain('No se puede cambiar cuál es la forma de pago en efectivo');
    expect(texto).toContain('Se hace al cerrar los turnos.');
    expect(texto).not.toMatch(/desactiva|cambia cuál forma de pago en efectivo usa/);
  });

  it('409 por versión: ofrece recargar', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Editar MXN')?.click();
    await asentar(f);
    boton(ficha(), 'Guardar cambios')?.click();
    await asentar(f);
    ctl
      .expectOne(`${BASE}/monedas/m-1`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(f);
    boton(ficha(), 'Recargar')?.click();
    await asentar(f);
    ctl.expectOne(`${BASE}/monedas?pagina=1&tamano=200`).flush(pag([{ ...MXN, version: 9 }]));
    await asentar(f);
    expect(ficha().querySelector('[data-error]')).toBeNull();
  });

  it('criterio 7: axe sin violaciones en la lista y en el panel', async () => {
    const { f, el } = await montar();
    expect(await violacionesAxe(el)).toEqual([]);
    boton(el, 'Nuevo elemento')?.click();
    await asentar(f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
