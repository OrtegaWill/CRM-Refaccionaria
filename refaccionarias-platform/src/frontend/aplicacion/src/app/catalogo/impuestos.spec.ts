import { TestBed } from '@angular/core/testing';
import { FilasServicio } from '@ui/pesados';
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
import { Impuestos } from './impuestos';

const I = `${API}/cat/impuestos`;
const IVA = {
  id: 'im-1',
  clave: 'IVA',
  nombre: 'IVA de prueba',
  tasa: 8.5,
  activo: true,
  version: 3,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(p = ['cat.producto.consultar', 'cat.producto.administrar'], filas = [IVA]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Impuestos);
  f.detectChanges();
  if (p.includes('cat.producto.consultar'))
    ctl.expectOne(`${I}?pagina=1&tamano=50`).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Impuestos (IT-029 C6; SPEC-CAT-001 §5.1, FR-CAT-008)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista con la tasa como porcentaje, sin redondearla', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('IVA de prueba');
    expect(m.el.textContent).toContain('8.5 %');
  });

  it('sin impuestos invita a crear el primero y no inventa valores', async () => {
    const m = await montar(undefined, []);
    expect(m.el.textContent).toContain('Todavía no hay impuestos');
  });

  it('alta: clave, nombre y tasa de 0 a 100; cuerpo exacto con Idempotency-Key', async () => {
    const m = await montar();
    boton(m.el, 'Nuevo impuesto')?.click();
    await asentar(m.f);
    boton(panel(), 'Crear impuesto')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Escribe la clave');
    expect(panel().textContent).toContain('porcentaje de 0 a 100');
    m.ctl.expectNone(I);
    escribir(campoPorEtiqueta(panel(), 'Clave'), 'EXE');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Exento de prueba');
    escribir(campoPorEtiqueta(panel(), 'Tasa (%)'), '101');
    boton(panel(), 'Crear impuesto')?.click();
    await asentar(m.f);
    m.ctl.expectNone(I);
    escribir(campoPorEtiqueta(panel(), 'Tasa (%)'), '0');
    boton(panel(), 'Crear impuesto')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(I);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ clave: 'EXE', nombre: 'Exento de prueba', tasa: 0 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'cat.impuesto.clave_repetida' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('con esa clave');
  });

  it('edición: solo lo que cambió y version; desactivar manda activo:false', async () => {
    const m = await montar();
    boton(m.el, 'Editar IVA de prueba')?.click();
    await asentar(m.f);
    expect(campoPorEtiqueta(panel(), 'Clave')?.disabled).toBe(true);
    escribir(campoPorEtiqueta(panel(), 'Tasa (%)'), '16');
    (panel().querySelector('[data-activo]') as HTMLInputElement).click();
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${I}/im-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ tasa: 16, activo: false, version: 3 });
  });

  it('sin cat.producto.administrar no hay alta ni edición; sin consultar no se pide nada', async () => {
    const m = await montar(['cat.producto.consultar']);
    expect(boton(m.el, 'Nuevo impuesto')).toBeNull();
    expect(boton(m.el, 'Editar IVA de prueba')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const s = await montar([]);
    expect(s.el.textContent).toContain('No tienes permiso');
    s.ctl.expectNone((r) => r.url.startsWith(I));
  });

  it('un error al listar se dice como error, no como lista vacía', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('cat.producto.consultar'));
    const f = TestBed.createComponent(Impuestos);
    f.detectChanges();
    ctl.expectOne(`${I}?pagina=1&tamano=50`).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.textContent).not.toContain('Todavía no hay');
  });

  it('IT-485: el tamaño de página sale del interruptor «Ver 50 filas»: ajustado pide lo que cabe, encendido 50', async () => {
    const { f, ctl, el } = await montar();
    TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
    expect(el.querySelector('ui-interruptor-filas [data-ver-50]')).not.toBeNull();
    TestBed.inject(FilasServicio).ajustarA(38 + 13 * 36);
    f.detectChanges();
    ctl.expectOne(`${I}?pagina=1&tamano=13`).flush(pagina([]));
    await asentar(f);
    (el.querySelector('[data-ver-50]') as HTMLInputElement).click();
    f.detectChanges();
    ctl.expectOne(`${I}?pagina=1&tamano=50`).flush(pagina([]));
    await asentar(f);
  });

  it('IT-485: al cambiar el tamaño de página se vuelve a la página 1', async () => {
    const { f, ctl, el } = await montar();
    TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
    TestBed.inject(FilasServicio).ajustarA(38 + 13 * 36);
    f.detectChanges();
    ctl.expectOne(`${I}?pagina=1&tamano=13`).flush({ ...pagina([IVA], 13), total: 100 });
    await asentar(f);
    (el.querySelector('[data-siguiente]') as HTMLButtonElement).click();
    f.detectChanges();
    ctl.expectOne(`${I}?pagina=2&tamano=13`).flush({ ...pagina([IVA], 13), total: 100, pagina: 2 });
    await asentar(f);
    (el.querySelector('[data-ver-50]') as HTMLInputElement).click();
    f.detectChanges();
    ctl.expectOne(`${I}?pagina=1&tamano=50`).flush(pagina([IVA]));
    await asentar(f);
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Nuevo impuesto')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
