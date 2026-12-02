import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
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
import { ALMACEN_A, ALMACEN_B, INV } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Almacenes } from './almacenes';

const UBICACION = {
  id: 'ub-1',
  almacenId: 'al-1',
  padreId: null,
  nivel: 'zona',
  clave: 'Z1',
  nombre: 'Zona de prueba',
  activo: true,
  version: 4,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(
  p = ['inv.existencia.consultar', 'core.sucursal.administrar'],
  filas: object[] = [ALMACEN_A, ALMACEN_B],
) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Almacenes);
  f.detectChanges();
  if (p.includes('inv.existencia.consultar'))
    ctl.expectOne(`${INV}/almacenes?pagina=1&tamano=50`).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Almacenes y ubicaciones (IT-030; SPEC-INV-001 §5.1, FR-INV-001, DEC-127)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista con el tipo «no vendible» y su estado', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Almacén de prueba uno');
    expect(m.el.textContent).toContain('No vendible');
    expect(m.el.textContent).toContain('Activo');
  });

  it('sin almacenes invita a crear el primero y no inventa ninguno', async () => {
    const m = await montar(undefined, []);
    expect(m.el.textContent).toContain('Todavía no hay almacenes');
  });

  it('alta: clave y nombre obligatorios; cuerpo exacto con Idempotency-Key; error de clave repetida', async () => {
    const m = await montar();
    boton(m.el, 'Nuevo almacén')?.click();
    await asentar(m.f);
    boton(panel(), 'Crear almacén')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Escribe la clave');
    expect(panel().textContent).toContain('Escribe el nombre');
    m.ctl.expectNone(`${INV}/almacenes`);
    escribir(campoPorEtiqueta(panel(), 'Clave'), 'AL9');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Almacén nuevo de prueba');
    boton(panel(), 'Crear almacén')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/almacenes`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      clave: 'AL9',
      nombre: 'Almacén nuevo de prueba',
      tipo: 'vendible',
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'inv.almacen.clave_repetida' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'Ya existe un almacén con esa clave',
    );
  });

  it('edición: solo lo que cambió y version; desactivar con existencia se dice con su texto', async () => {
    const m = await montar();
    boton(m.el, 'Editar Almacén de prueba uno')?.click();
    await asentar(m.f);
    expect(campoPorEtiqueta(panel(), 'Clave')?.disabled).toBe(true);
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Otro nombre de prueba');
    (panel().querySelector('[data-activo]') as HTMLInputElement).click();
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/almacenes/al-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ nombre: 'Otro nombre de prueba', activo: false, version: 2 });
    q.flush({ codigo: 'inv.almacen.con_existencia' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('tiene existencia');
  });

  it('un almacén no se borra: no hay botón de borrar', async () => {
    const m = await montar();
    expect(boton(m.el, 'Borrar')).toBeNull();
    expect(boton(m.el, 'Eliminar')).toBeNull();
  });

  it('sin core.sucursal.administrar no hay alta ni edición, pero sí ubicaciones; sin consultar no se pide nada', async () => {
    const m = await montar(['inv.existencia.consultar']);
    expect(boton(m.el, 'Nuevo almacén')).toBeNull();
    expect(boton(m.el, 'Editar Almacén de prueba uno')).toBeNull();
    expect(boton(m.el, 'Ubicaciones de Almacén de prueba uno')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const s = await montar([]);
    expect(s.el.textContent).toContain('No tienes permiso');
    s.ctl.expectNone((r) => r.url.startsWith(`${INV}/almacenes`));
  });

  it('un error al listar se dice como error, no como lista vacía', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('inv.existencia.consultar'));
    const f = TestBed.createComponent(Almacenes);
    f.detectChanges();
    ctl
      .expectOne(`${INV}/almacenes?pagina=1&tamano=50`)
      .flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.textContent).not.toContain('Todavía no hay');
  });

  it('ubicaciones: lista del almacén, alta con cuerpo exacto y desactivar con version', async () => {
    const m = await montar();
    boton(m.el, 'Ubicaciones de Almacén de prueba uno')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/ubicaciones?pagina=1&tamano=200&almacenId=al-1`)
      .flush(pagina([UBICACION], 200));
    await asentar(m.f);
    expect(panel().textContent).toContain('Zona de prueba');
    escribir(campoPorEtiqueta(panel(), 'Clave de la ubicación'), 'Z2');
    escribir(campoPorEtiqueta(panel(), 'Nombre de la ubicación'), 'Otra zona de prueba');
    boton(panel(), 'Agregar ubicación')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/ubicaciones`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      almacenId: 'al-1',
      nivel: 'zona',
      clave: 'Z2',
      nombre: 'Otra zona de prueba',
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'inv.ubicacion.clave_repetida' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('con esa clave');
    boton(panel(), 'Desactivar Zona de prueba')?.click();
    await asentar(m.f);
    const p = m.ctl.expectOne(`${INV}/ubicaciones/ub-1`);
    expect(p.request.method).toBe('PUT');
    expect(p.request.body).toEqual({ activo: false, version: 4 });
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Nuevo almacén')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
