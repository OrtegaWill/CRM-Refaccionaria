import { HttpRequest } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ControlServicio } from '@nucleo/control';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { elegirOpcion } from '../../../pruebas/inv';
import { Bitacora } from './bitacora';

const RUTA = `${API}/core/bitacora`;
const REG = {
  id: 'b-1',
  creadoEn: '2026-12-01T10:00:00-06:00',
  usuario: { id: 'u-1', nombre: 'Ana Pérez' },
  dispositivoId: 'pc-1',
  entidad: 'core_parametro_valor',
  entidadId: 'p-1',
  accion: 'parametro.editar',
  valoresAnteriores: { valor: 5 },
  valoresNuevos: { valor: 8 },
  autorizacionId: null,
  correlacion: 'c-1',
};
const pag = (datos: object[]) => ({ datos, pagina: 1, tamano: 50, total: datos.length });
const esBitacora = (r: HttpRequest<unknown>) => r.url === RUTA;
const USUARIO = '3f2b8c1e-7a4d-4c0a-9e51-0b6d2f8a1c34';
const PERMISOS = [{ permiso: 'core.bitacora.consultar', limite: null }];

async function montar(permisos = PERMISOS) {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Bitacora);
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Bitácora (IT-020, alcance 4; SPEC-CORE-002 §5.1 y §9)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('criterio 5: abre con un rango de 7 días y pide desde, hasta, pagina y tamano', async () => {
    const { ctl, f, el } = await montar();
    const q = ctl.expectOne(esBitacora);
    expect(q.request.method).toBe('GET');
    expect(q.request.params.get('desde')).toMatch(/Z$/);
    expect(q.request.params.get('hasta')).toMatch(/Z$/);
    expect(q.request.params.get('pagina')).toBe('1');
    expect(q.request.params.get('tamano')).toBe('50');
    q.flush(pag([REG]));
    await asentar(f);
    expect(el.textContent).toContain('Ana Pérez');
  });

  it('un rango de más de 31 días no se envía y dice cómo corregirlo', async () => {
    const { ctl, f, el } = await montar();
    ctl.expectOne(esBitacora).flush(pag([]));
    await asentar(f);
    escribir(el.querySelector('#bitacora-desde'), '2026-01-01T00:00');
    escribir(el.querySelector('#bitacora-hasta'), '2026-03-01T00:00');
    (el.querySelector('form button[type="submit"]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectNone(esBitacora);
    expect(el.querySelector('[data-error-rango]')?.textContent).toContain('31 días');
  });

  it('sin fechas no consulta: el rango es obligatorio', async () => {
    const { ctl, f, el } = await montar();
    ctl.expectOne(esBitacora).flush(pag([]));
    await asentar(f);
    escribir(el.querySelector('#bitacora-desde'), '');
    (el.querySelector('form button[type="submit"]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectNone(esBitacora);
    expect(el.querySelector('[data-error-rango]')?.textContent).toContain('Elige la fecha');
  });

  it('los filtros de usuario, entidad y acción viajan en la consulta', async () => {
    const { ctl, f, el } = await montar();
    ctl.expectOne(esBitacora).flush(pag([]));
    await asentar(f);
    escribir(el.querySelectorAll('ui-campo input')[0], USUARIO);
    escribir(el.querySelectorAll('ui-campo input')[1], 'core_serie_folio');
    escribir(el.querySelectorAll('ui-campo input')[2], 'serie.crear');
    (el.querySelector('form button[type="submit"]') as HTMLButtonElement).click();
    await asentar(f);
    const q = ctl.expectOne(esBitacora);
    expect(q.request.params.get('usuarioId')).toBe(USUARIO);
    expect(q.request.params.get('entidad')).toBe('core_serie_folio');
    expect(q.request.params.get('accion')).toBe('serie.crear');
    q.flush(pag([]));
  });

  it('IT-721 criterio 1: un usuario que no es GUID no llama al servidor y dice cómo corregirlo', async () => {
    const { ctl, f, el } = await montar();
    ctl.expectOne(esBitacora).flush(pag([]));
    await asentar(f);
    escribir(el.querySelectorAll('ui-campo input')[0], 'Ana');
    (el.querySelector('form button[type="submit"]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectNone(esBitacora);
    expect(el.querySelector('ui-campo p.error[role="alert"]')?.textContent).toContain(
      'Escribe el identificador completo del usuario',
    );
    expect(el.querySelector('[data-error]')).toBeNull();
  });

  it('IT-721 criterio 2: un GUID sin resultados deja la pantalla quieta, una sola consulta', async () => {
    const { ctl, f, el } = await montar();
    ctl.expectOne(esBitacora).flush(pag([]));
    await asentar(f);
    escribir(el.querySelectorAll('ui-campo input')[0], USUARIO);
    (el.querySelector('form button[type="submit"]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectOne(esBitacora).flush(pag([]));
    await asentar(f);
    ctl.expectNone(esBitacora);
  });

  it('IT-721 criterio 3: con un error del servidor y el alto medido cambiando al mostrarse el aviso, no hay segunda consulta', async () => {
    const { ctl, f, el } = await montar();
    ctl.expectOne(esBitacora).flush(pag([]));
    await asentar(f);
    escribir(el.querySelectorAll('ui-campo input')[0], USUARIO);
    (el.querySelector('form button[type="submit"]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectOne(esBitacora).flush({ error: 'x' }, { status: 400, statusText: 'Bad Request' });
    await asentar(f);
    expect(el.querySelector('[data-error]')).not.toBeNull();
    ctl.expectNone(esBitacora);
  });

  it('el detalle muestra la diferencia antes y después', async () => {
    const { ctl, f, el } = await montar();
    ctl.expectOne(esBitacora).flush(pag([REG]));
    await asentar(f);
    boton(el, 'Ver el detalle')?.click();
    await asentar(f);
    const tabla = capa().querySelector('[data-diferencia]') as HTMLElement;
    expect(tabla.textContent).toContain('valor');
    expect(tabla.textContent).toContain('5');
    expect(tabla.textContent).toContain('8');
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('criterio 6: solo lectura. Ninguna acción de cambio en pantalla ni en el servicio, y solo hay GET', async () => {
    const { ctl, f, el } = await montar();
    ctl.expectOne(esBitacora).flush(pag([REG]));
    await asentar(f);
    boton(el, 'Ver el detalle')?.click();
    await asentar(f);
    const textos = [el, capa()]
      .flatMap((r) => Array.from(r.querySelectorAll('button')))
      .map((b) => (b.textContent ?? '').toLowerCase());
    for (const prohibido of [
      'editar',
      'eliminar',
      'borrar',
      'guardar',
      'modificar',
      'nuevo',
      'crear',
    ])
      expect(textos.some((t) => t.includes(prohibido))).toBe(false);
    const metodos = Object.getOwnPropertyNames(ControlServicio.prototype).filter((m) =>
      /bitacora/i.test(m),
    );
    expect(metodos).toEqual(['consultarBitacora']);
    ctl.expectNone((r) => r.method !== 'GET');
  });

  it('sin core.bitacora.consultar no pide nada', async () => {
    const { ctl, el } = await montar([{ permiso: 'core.rol.administrar', limite: null }]);
    ctl.expectNone(esBitacora);
    expect(el.textContent).toContain('No tienes permiso para consultar la bitácora');
  });

  it('criterio 7: axe sin violaciones', async () => {
    const { ctl, f, el } = await montar();
    ctl.expectOne(esBitacora).flush(pag([REG]));
    await asentar(f);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('diseño 2026-12: quien administra usuarios elige al usuario en un combo, y puede volver a «Todos los usuarios»', async () => {
    const { ctl, f, el } = await montar([
      ...PERMISOS,
      { permiso: 'core.usuario.administrar', limite: null },
    ]);
    ctl.expectOne(esBitacora).flush(pag([]));
    ctl
      .expectOne((r) => r.url === `${API}/core/usuarios`)
      .flush({
        datos: [{ id: USUARIO, nombre: 'Ana Pérez', nombreAcceso: 'ana' }],
        pagina: 1,
        tamano: 200,
        total: 1,
      });
    await asentar(f);
    // Ya no se escribe el identificador.
    expect(el.textContent).not.toContain('Usuario (identificador)');
    await elegirOpcion(() => asentar(f), el, 'Usuario', 'Ana Pérez');
    (el.querySelector('form button[type="submit"]') as HTMLButtonElement).click();
    await asentar(f);
    const q = ctl.expectOne(esBitacora);
    expect(q.request.params.get('usuarioId')).toBe(USUARIO);
    q.flush(pag([]));
    await asentar(f);
    await elegirOpcion(() => asentar(f), el, 'Usuario', 'Todos los usuarios');
    (el.querySelector('form button[type="submit"]') as HTMLButtonElement).click();
    await asentar(f);
    const t = ctl.expectOne(esBitacora);
    expect(t.request.params.has('usuarioId')).toBe(false);
    t.flush(pag([]));
  });

  it('diseño 2026-12: «Quitar filtros» deja usuario, entidad y acción en «Todos» y consulta con el mismo rango', async () => {
    const { ctl, f, el } = await montar();
    const primera = ctl.expectOne(esBitacora);
    const desde = primera.request.params.get('desde');
    primera.flush(pag([]));
    await asentar(f);
    expect(el.querySelector('[data-quitar-filtros]')).toBeNull();
    escribir(el.querySelectorAll('ui-campo input')[1], 'core_serie_folio');
    escribir(el.querySelectorAll('ui-campo input')[2], 'serie.crear');
    await asentar(f);
    (el.querySelector('[data-quitar-filtros]') as HTMLButtonElement).click();
    await asentar(f);
    const q = ctl.expectOne(esBitacora);
    expect(q.request.params.has('entidad')).toBe(false);
    expect(q.request.params.has('accion')).toBe(false);
    expect(q.request.params.get('desde')).toBe(desde);
    q.flush(pag([]));
    await asentar(f);
    expect(el.querySelector('[data-quitar-filtros]')).toBeNull();
  });
});
