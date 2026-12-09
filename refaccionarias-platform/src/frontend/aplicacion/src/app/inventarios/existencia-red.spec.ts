import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { CONCEPTO_A, INV, elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { ExistenciaRed } from './existencia-red';

const URL = `${INV}/existencia-red?conceptoId=c-1`;
const SUCURSAL_HAY = {
  sucursalId: 'su-2',
  nombre: 'Sucursal Ficticia Sur',
  hayExistencia: true,
  fechaCorte: '2026-12-09T08:00:00-06:00',
  antiguedadMin: 12,
  estadoDato: 'vigente',
};
const SUCURSAL_NO = {
  sucursalId: 'su-3',
  nombre: 'Sucursal Ficticia Este',
  hayExistencia: false,
  fechaCorte: '2026-12-08T08:00:00-06:00',
  antiguedadMin: 1500,
  estadoDato: 'atrasado',
};
const RESPUESTA = {
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  disponibleEnRed: true,
  sucursales: [SUCURSAL_HAY, SUCURSAL_NO],
};
const BASE = ['inv.existencia.consultar', 'cat.producto.consultar'];

async function montar(p = BASE) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(ExistenciaRed);
  f.detectChanges();
  const esperar = () => asentar(f);
  await esperar();
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar };
}

async function consultar(m: Awaited<ReturnType<typeof montar>>) {
  escribir(m.el.querySelector('app-selector-concepto ui-busqueda input'), 'COD');
  await new Promise((r) => setTimeout(r, 400));
  await m.esperar();
  m.ctl.expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=COD`).flush(pagina([CONCEPTO_A], 20));
  await m.esperar();
  await elegirOpcion(
    m.esperar,
    m.el.querySelector('app-selector-concepto') as HTMLElement,
    'Producto',
    'COD-001',
  );
  (m.el.querySelector('[data-consultar]') as HTMLButtonElement).click();
  await m.esperar();
}

describe('Existencia en otras sucursales (IT-465; SPEC-INV-003 §5.3, AC-INV-14, FR-INV-016)', () => {
  afterEach(limpiar);

  it('consulta por conceptoId, muestra fecha por sucursal y pasa axe', async () => {
    const m = await montar();
    await consultar(m);
    const q = m.ctl.expectOne(URL);
    expect(q.request.method).toBe('GET');
    q.flush(RESPUESTA);
    await m.esperar();
    expect(m.el.querySelectorAll('[data-sucursal]').length).toBe(2);
    expect(m.el.textContent).toContain('Hay');
    expect(m.el.textContent).toContain('Atrasado');
    expect(m.el.textContent).toContain('hace 12 min');
    expect(m.el.textContent).toContain('hace 1 d');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin el permiso de cantidad no hay columna, aunque la respuesta traiga disponible', async () => {
    const m = await montar();
    await consultar(m);
    m.ctl
      .expectOne(URL)
      .flush({ ...RESPUESTA, sucursales: [{ ...SUCURSAL_HAY, disponible: 17.5 }] });
    await m.esperar();
    expect(m.el.textContent).not.toContain('17.5');
    expect(m.el.querySelector('th.cifra')).toBeNull();
  });

  it('con el permiso de cantidad y el dato, muestra la cantidad exacta', async () => {
    const m = await montar([...BASE, 'inv.existencia.consultar_red_cantidad']);
    await consultar(m);
    m.ctl
      .expectOne(URL)
      .flush({ ...RESPUESTA, sucursales: [{ ...SUCURSAL_HAY, disponible: 17.5 }] });
    await m.esperar();
    expect(m.el.textContent).toContain('17.5');
  });

  it('con el permiso pero sin el campo (el servidor lo omitió) no inventa cantidades', async () => {
    const m = await montar([...BASE, 'inv.existencia.consultar_red_cantidad']);
    await consultar(m);
    m.ctl.expectOne(URL).flush(RESPUESTA);
    await m.esperar();
    expect(m.el.querySelector('th.cifra')).toBeNull();
  });

  it('disponibleEnRed falso: dice que no es definitivo', async () => {
    const m = await montar();
    await consultar(m);
    m.ctl.expectOne(URL).flush({ ...RESPUESTA, disponibleEnRed: false, sucursales: [SUCURSAL_NO] });
    await m.esperar();
    const aviso = m.el.querySelector('[data-resumen]')?.textContent ?? '';
    expect(aviso).toContain('no es definitivo');
    expect(aviso).not.toContain('Hay existencia reportada');
  });

  it('sin otras sucursales con datos lo dice', async () => {
    const m = await montar();
    await consultar(m);
    m.ctl.expectOne(URL).flush({ ...RESPUESTA, disponibleEnRed: false, sucursales: [] });
    await m.esperar();
    expect(m.el.querySelector('[data-sin-sucursales]')).not.toBeNull();
  });

  it('un error se dice y se puede reintentar', async () => {
    const m = await montar();
    await consultar(m);
    m.ctl.expectOne(URL).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await m.esperar();
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    boton(m.el, 'Reintentar')?.click();
    await m.esperar();
    m.ctl.expectOne(URL).flush(RESPUESTA);
    await m.esperar();
    expect(m.el.querySelector('[data-error]')).toBeNull();
  });

  it('sin elegir producto no consulta y lo dice', async () => {
    const m = await montar();
    (m.el.querySelector('[data-consultar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(URL);
    expect(m.el.textContent).toContain('Elige el producto');
  });

  it('sin permiso de existencias o de catálogo lo dice', async () => {
    const s = await montar(['cat.producto.consultar']);
    expect(s.el.textContent).toContain('No tienes permiso para consultar las existencias');
  });

  it('sin permiso de catálogo avisa y no ofrece buscar', async () => {
    const c = await montar(['inv.existencia.consultar']);
    expect(c.el.querySelector('[data-sin-catalogo]')).not.toBeNull();
  });
});
