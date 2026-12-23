import { TestBed } from '@angular/core/testing';
import { Unidad } from '@nucleo/terceros';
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
import { Unidades } from './unidades';

const L = `${API}/ter/unidades`;
const LISTA = `${L}?pagina=1&tamano=50&estado=activa`;
const CAMBIO = `${L}/u-1/cambiar-propietario`;
const U: Unidad = {
  id: 'u-1',
  tipoUnidadId: 'tu-1',
  tipoUnidad: { id: 'tu-1', nombre: 'Tipo de prueba' },
  identificador: 'AB-123',
  descripcion: 'Unidad de prueba',
  medidaUso: 'kilometros',
  lecturaUso: 1500,
  estado: 'activa',
  propietarioActual: { terceroId: 't-1', nombre: 'Ana Pérez', desde: '2026-11-01T10:00:00-06:00' },
  version: 7,
};
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement;

async function montar(claves = ['ter.unidad.administrar', 'ter.tercero.consultar']) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...claves));
  const f = TestBed.createComponent(Unidades);
  f.detectChanges();
  ctl.expectOne(LISTA).flush(pagina([U]));
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  return { f, ctl, el };
}
type Montaje = Awaited<ReturnType<typeof montar>>;

async function abrir(m: Montaje) {
  // Diseño 2026-12: «Cambiar propietario» está en «Más acciones» de la fila.
  (m.el.querySelector('[data-mas-acciones]') as HTMLElement).click();
  await asentar(m.f);
  (document.querySelector('.ui-dialogo [data-cambiar-propietario]') as HTMLElement).click();
  await asentar(m.f);
}

async function elegir(m: Montaje, motivo = '') {
  const buscar = panel().querySelector('ui-busqueda input') as HTMLInputElement;
  escribir(buscar, 'Beto');
  buscar.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
  await asentar(m.f);
  m.ctl
    .expectOne(`${API}/ter/terceros?pagina=1&tamano=20&q=Beto&rol=cliente`)
    .flush(pagina([{ id: 't-2', nombre: 'Beto Ruiz' }]));
  await asentar(m.f);
  (panel().querySelector('ui-selector [role="combobox"]') as HTMLElement).click();
  await asentar(m.f);
  (document.querySelector('[role="option"]') as HTMLElement).click();
  await asentar(m.f);
  if (motivo) escribir(campoPorEtiqueta(panel(), 'Motivo (opcional)'), motivo);
  await asentar(m.f);
}

async function pulsar(m: Montaje, raiz: HTMLElement, texto: string) {
  boton(raiz, texto)?.click();
  await asentar(m.f);
}

async function enviar(m: Montaje) {
  await pulsar(m, panel(), 'Cambiar propietario');
  await pulsar(m, dialogo(), 'Confirmar cambio');
  return m.ctl.expectOne(CAMBIO);
}

describe('Cambio de propietario (IT-633; SPEC-TER-001 §6.4, BR-TER-004, US-TER-006)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('BR-TER-004 confirma con ambos nombres, envía version y clave y relee la lista', async () => {
    const m = await montar();
    await abrir(m);
    expect(panel().querySelector('[data-actual]')?.textContent).toContain('Ana Pérez');
    await elegir(m, '  Venta de la unidad  ');
    await pulsar(m, panel(), 'Cambiar propietario');
    m.ctl.expectNone(CAMBIO);
    expect(dialogo().textContent).toContain('de Ana Pérez a Beto Ruiz');
    await pulsar(m, dialogo(), 'Confirmar cambio');
    const q = m.ctl.expectOne(CAMBIO);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      nuevoPropietarioId: 't-2',
      motivo: 'Venta de la unidad',
      version: 7,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({});
    await asentar(m.f);
    expect(panel()).toBeNull();
    m.ctl
      .expectOne(LISTA)
      .flush(
        pagina([
          { ...U, version: 8, propietarioActual: { ...U.propietarioActual, nombre: 'Beto Ruiz' } },
        ]),
      );
    await asentar(m.f);
    expect(m.el.textContent).toContain('Beto Ruiz');
    expect(m.el.textContent).not.toContain('Ana Pérez');
  });

  it('cancelar la confirmación no envía nada; sin motivo no se manda el campo', async () => {
    const m = await montar();
    await abrir(m);
    await elegir(m);
    await pulsar(m, panel(), 'Cambiar propietario');
    await pulsar(m, dialogo(), 'Cancelar');
    m.ctl.expectNone(CAMBIO);
    const q = await enviar(m);
    expect(q.request.body).toEqual({ nuevoPropietarioId: 't-2', version: 7 });
  });

  it('sin cliente elegido no se envía', async () => {
    const m = await montar();
    await abrir(m);
    await pulsar(m, panel(), 'Cambiar propietario');
    expect(dialogo()).toBeNull();
    expect(panel().textContent).toContain('Elige al cliente nuevo');
  });

  it('una respuesta perdida se reintenta con la misma clave y el mismo cuerpo', async () => {
    const m = await montar();
    await abrir(m);
    await elegir(m, 'Venta');
    const q = await enviar(m);
    const clave = q.request.headers.get('Idempotency-Key');
    q.error(new ProgressEvent('error'), { status: 0, statusText: '' });
    await asentar(m.f);
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    await pulsar(m, panel(), 'Reintentar');
    const otra = m.ctl.expectOne(CAMBIO);
    expect(otra.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(otra.request.body).toEqual(q.request.body);
  });

  it('cerrar sin respuesta pide confirmación', async () => {
    const m = await montar();
    await abrir(m);
    await elegir(m);
    (await enviar(m)).error(new ProgressEvent('error'), { status: 0, statusText: '' });
    await asentar(m.f);
    await pulsar(m, panel(), 'Cancelar');
    expect(dialogo().textContent).toContain('pudo quedar cambiado');
    expect(panel()).not.toBeNull();
  });

  for (const [codigo, texto] of [
    ['ter.unidad.mismo_propietario', 'ya es el propietario'],
    ['ter.unidad.propietario_no_valido', 'no tiene el rol de cliente'],
    ['ter.unidad.en_baja', 'dada de baja'],
  ]) {
    it(`${codigo} se muestra sin borrar lo capturado`, async () => {
      const m = await montar();
      await abrir(m);
      await elegir(m, 'Venta');
      (await enviar(m)).flush({ codigo }, { status: 422, statusText: 'x' });
      await asentar(m.f);
      expect(panel().querySelector('[data-error]')?.textContent).toContain(texto);
      expect(campoPorEtiqueta(panel(), 'Motivo (opcional)')?.value).toBe('Venta');
      expect(panel().querySelector('ui-selector')?.textContent).toContain('Beto Ruiz');
    });
  }

  it('409: relee la unidad, avisa el propietario vigente y no reenvía; al confirmar usa la version nueva', async () => {
    const m = await montar();
    await abrir(m);
    await elegir(m);
    const q = await enviar(m);
    q.flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectOne(`${L}/u-1`).flush({
      ...U,
      version: 9,
      propietarioActual: { ...U.propietarioActual, terceroId: 't-3', nombre: 'Carla Soto' },
    });
    await asentar(m.f);
    m.ctl.expectNone(CAMBIO);
    expect(panel().querySelector('[data-aviso]')?.textContent).toContain('Carla Soto');
    const otra = await enviar(m);
    expect(otra.request.body).toEqual({ nuevoPropietarioId: 't-2', version: 9 });
    expect(otra.request.headers.get('Idempotency-Key')).not.toBe(
      q.request.headers.get('Idempotency-Key'),
    );
  });

  it('no se ofrece en una unidad de baja', async () => {
    const m = await montar();
    await pulsar(m, m.el, 'De baja');
    m.ctl
      .expectOne(`${L}?pagina=1&tamano=50&estado=baja`)
      .flush(pagina([{ ...U, estado: 'baja' }]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('AB-123');
    (m.el.querySelector('[data-mas-acciones]') as HTMLElement).click();
    await asentar(m.f);
    expect(document.querySelector('.ui-dialogo [data-reactivar]')).not.toBeNull();
    expect(document.querySelector('.ui-dialogo [data-cambiar-propietario]')).toBeNull();
  });

  it('sin ter.unidad.administrar no se ofrece', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('ter.tercero.consultar'));
    const f = TestBed.createComponent(Unidades);
    f.detectChanges();
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('[data-cambiar-propietario]')).toBeNull();
    ctl.expectNone((r) => r.url.startsWith(L));
  });

  it('sin ter.tercero.consultar dice qué permiso falta y no busca', async () => {
    const m = await montar(['ter.unidad.administrar']);
    await abrir(m);
    expect(panel().textContent).toContain('ter.tercero.consultar');
    expect(panel().querySelector('ui-busqueda')).toBeNull();
  });

  it('axe: el panel', async () => {
    const m = await montar();
    await abrir(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
