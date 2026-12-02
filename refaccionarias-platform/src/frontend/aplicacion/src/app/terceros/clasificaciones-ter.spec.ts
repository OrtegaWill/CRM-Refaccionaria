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
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { ClasificacionesTer } from './clasificaciones-ter';

const CL = `${API}/ter/clasificaciones`;
const TI = `${API}/ter/tipos-unidad`;
const CLASIF = {
  id: 'cl-1',
  clave: 'MAY',
  nombre: 'Mayorista de prueba',
  activa: true,
  version: 4,
};
const TIPO = {
  id: 'tu-1',
  clave: 'CAM',
  nombre: 'Camión de prueba',
  medidaUso: 'kilometros',
  activo: true,
  version: 2,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(
  p = ['ter.tercero.consultar', 'ter.tercero.editar', 'ter.unidad.administrar'],
) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(ClasificacionesTer);
  f.detectChanges();
  ctl.expectOne(`${CL}?pagina=1&tamano=50`).flush(pagina([CLASIF]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function irATipos(m: Awaited<ReturnType<typeof montar>>, filas: object[] = [TIPO]) {
  boton(m.el, 'Tipos de unidad')?.click();
  await asentar(m.f);
  m.ctl.expectOne(`${TI}?pagina=1&tamano=50`).flush(pagina(filas));
  await asentar(m.f);
}

describe('Clasificaciones de clientes y tipos de unidad (IT-029 C1; SPEC-TER-001 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las clasificaciones y cambia a los tipos de unidad', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Mayorista de prueba');
    await irATipos(m);
    expect(m.el.textContent).toContain('Camión de prueba');
    expect(m.el.textContent).toContain('Kilómetros');
  });

  it('sin tipos, la lista vacía invita a crear el primero', async () => {
    const m = await montar();
    await irATipos(m, []);
    expect(m.el.textContent).toContain('Todavía no hay tipos de unidad');
    expect(m.el.textContent).toContain('Nuevo tipo de unidad');
  });

  it('alta de tipo de unidad: clave, nombre y medida obligatorias; cuerpo exacto', async () => {
    const m = await montar();
    await irATipos(m, []);
    boton(m.el, 'Nuevo tipo de unidad')?.click();
    await asentar(m.f);
    boton(panel(), 'Crear tipo de unidad')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Escribe la clave');
    expect(panel().textContent).toContain('Elige si se mide');
    m.ctl.expectNone(TI);
    escribir(campoPorEtiqueta(panel(), 'Clave'), 'REM');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Remolque de prueba');
    boton(panel(), 'Horas')?.click();
    await asentar(m.f);
    boton(panel(), 'Crear tipo de unidad')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(TI);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      clave: 'REM',
      nombre: 'Remolque de prueba',
      medidaUso: 'horas',
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('alta de clasificación: cuerpo exacto y clave repetida con su mensaje', async () => {
    const m = await montar();
    boton(m.el, 'Nueva clasificación')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Clave'), 'MAY');
    escribir(campoPorEtiqueta(panel(), 'Nombre'), 'Otra');
    boton(panel(), 'Crear clasificación')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(CL);
    expect(q.request.body).toEqual({ clave: 'MAY', nombre: 'Otra' });
    q.flush({ codigo: 'ter.clasificacion.clave_repetida' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain('con esa clave');
  });

  it('edición: solo lo que cambió, con version; desactivar manda activo:false', async () => {
    const m = await montar();
    await irATipos(m);
    boton(m.el, 'Editar Camión de prueba')?.click();
    await asentar(m.f);
    (panel().querySelector('[data-activo]') as HTMLInputElement).click();
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${TI}/tu-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ activo: false, version: 2 });
  });

  it('un error al listar se dice como error, nunca como «todavía no hay»', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('ter.tercero.consultar'));
    const f = TestBed.createComponent(ClasificacionesTer);
    f.detectChanges();
    ctl
      .expectOne(`${CL}?pagina=1&tamano=50`)
      .flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.textContent).not.toContain('Todavía no hay');
  });

  it('sin permiso de escritura no hay alta ni edición (clasificación: ter.tercero.editar)', async () => {
    const m = await montar(['ter.tercero.consultar', 'ter.unidad.administrar']);
    expect(boton(m.el, 'Nueva clasificación')).toBeNull();
    expect(boton(m.el, 'Editar Mayorista de prueba')).toBeNull();
    await irATipos(m);
    expect(boton(m.el, 'Nuevo tipo de unidad')).not.toBeNull();
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Nueva clasificación')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
