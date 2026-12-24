import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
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

async function montar(estado: 'activas' | 'baja' = 'activas') {
  const ctl = configurar();
  await conSesion(ctl, permisos('ter.unidad.administrar'));
  const f = TestBed.createComponent(Unidades);
  f.detectChanges();
  ctl
    .expectOne(`${L}?pagina=1&tamano=50&estado=activa`)
    .flush(pagina([estado === 'baja' ? { ...U, estado: 'baja' } : U]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Unidades (IT-024; SPEC-TER-001 §5.1, BR-TER-004)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las unidades activas con su propietario vigente y su lectura de uso', async () => {
    const { el } = await montar();
    expect(el.textContent).toContain('AB-123');
    expect(el.textContent).toContain('Ana Pérez');
    expect(el.textContent).toContain('1500 km');
  });

  it('D1: la columna «Acciones» (Editar, Propietarios, Más acciones) reserva 7 × --space-12 y no se corta en celular', async () => {
    const { el } = await montar();
    const estilo =
      (el.querySelector('ui-tabla [style*="--plantilla"]') as HTMLElement).getAttribute('style') ??
      '';
    expect(estilo).toContain('minmax(calc(var(--space-12) * 7), 5fr)');
  });

  it('sin ter.unidad.administrar no se consulta nada', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('ter.tercero.consultar'));
    const f = TestBed.createComponent(Unidades);
    f.detectChanges();
    await asentar(f);
    expect((f.nativeElement as HTMLElement).textContent).toContain('No tienes permiso');
    ctl.expectNone((r) => r.url.startsWith(L));
  });

  it('dar de baja: confirma y manda PUT con estado baja y version; reactivar manda estado activa (DEC-116)', async () => {
    const m = await montar();
    // Diseño 2026-12: «Dar de baja» y «Reactivar» están en «Más acciones» de la fila.
    (m.el.querySelector('[data-mas-acciones]') as HTMLElement).click();
    await asentar(m.f);
    (document.querySelector('.ui-dialogo [data-baja]') as HTMLElement).click();
    await asentar(m.f);
    boton(document.querySelector('.ui-dialogo') as HTMLElement, 'Dar de baja')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${L}/u-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ estado: 'baja', version: 7 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...U, estado: 'baja', version: 8 });
    await asentar(m.f);
    m.ctl.expectOne(`${L}?pagina=1&tamano=50&estado=activa`).flush(pagina([]));
    // Filtro de bajas y reactivación.
    boton(m.el, 'De baja')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${L}?pagina=1&tamano=50&estado=baja`)
      .flush(pagina([{ ...U, estado: 'baja', version: 8 }]));
    await asentar(m.f);
    (m.el.querySelector('[data-mas-acciones]') as HTMLElement).click();
    await asentar(m.f);
    (document.querySelector('.ui-dialogo [data-reactivar]') as HTMLElement).click();
    await asentar(m.f);
    boton(document.querySelector('.ui-dialogo') as HTMLElement, 'Reactivar')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${L}/u-1`).request.body).toEqual({ estado: 'activa', version: 8 });
  });

  it('IT-870: «Todas» pide estado=todos y una unidad de baja ofrece Reactivar', async () => {
    const m = await montar();
    boton(m.el, 'Todas')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${L}?pagina=1&tamano=50&estado=todos`)
      .flush(pagina([U, { ...U, id: 'u-2', estado: 'baja', version: 4 }]));
    await asentar(m.f);
    const mas = m.el.querySelectorAll<HTMLElement>('[data-mas-acciones]');
    mas[mas.length - 1].click();
    await asentar(m.f);
    expect(document.querySelector('.ui-dialogo [data-reactivar]')).not.toBeNull();
  });

  it('el historial de propietarios se pide al abrirlo y no se cambia desde él', async () => {
    const m = await montar();
    boton(m.el, 'Propietarios')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${L}/u-1/propietarios`).flush([
      { terceroId: 't-1', nombre: 'Ana Pérez', desde: '2026-11-01T10:00:00-06:00', hasta: null },
      {
        terceroId: 't-0',
        nombre: 'Beto Ruiz',
        desde: '2026-01-01T10:00:00-06:00',
        hasta: '2026-11-01T10:00:00-06:00',
      },
    ]);
    await asentar(m.f);
    expect(panel().textContent).toContain('Beto Ruiz');
    expect(panel().textContent).toContain('propietario actual');
    expect(panel().textContent).not.toContain('Cambiar propietario');
  });

  it('alta: pide tipo, identificador y propietario; el propietario sale de una búsqueda de clientes', async () => {
    const m = await montar();
    boton(m.el, 'Nueva unidad')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/ter/tipos-unidad?pagina=1&tamano=200`)
      .flush(pagina([{ id: 'tu-1', nombre: 'Tipo de prueba' }]));
    await asentar(m.f);
    boton(panel(), 'Crear unidad')?.click();
    await asentar(m.f);
    expect(panel().textContent).toContain('Elige el tipo de unidad');
    expect(panel().textContent).toContain('Elige al propietario');
    m.ctl.expectNone(L);
    const buscar = panel().querySelector('ui-busqueda input') as HTMLInputElement;
    escribir(buscar, 'Ana');
    buscar.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/ter/terceros?pagina=1&tamano=20&q=Ana&rol=cliente`)
      .flush(pagina([{ id: 't-1', nombre: 'Ana Pérez' }]));
    await asentar(m.f);
    expect(panel().querySelector('ui-selector')).not.toBeNull();
  });

  it('§8 el servidor manda `existente` junto al código: también se lee', async () => {
    const m = await montar();
    boton(m.el, 'Editar la unidad AB-123')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/ter/tipos-unidad?pagina=1&tamano=200`)
      .flush(pagina([{ id: 'tu-1', nombre: 'Tipo de prueba' }]));
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Identificador'), 'ZZ-999');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${L}/u-1`).flush(
      {
        codigo: 'ter.unidad.identificador_repetido',
        existente: { id: 'u-2', propietarioActual: { terceroId: 't-5', nombre: 'Carla Soto' } },
        ofreceCambioPropietario: true,
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(panel().querySelector('[data-existente]')?.textContent).toContain('Carla Soto');
  });

  it('la descripción es obligatoria: vacía no deja guardar, lo dice y nunca manda descripcion null', async () => {
    const m = await montar();
    boton(m.el, 'Editar la unidad AB-123')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/ter/tipos-unidad?pagina=1&tamano=200`)
      .flush(pagina([{ id: 'tu-1', nombre: 'Tipo de prueba' }]));
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Descripción'), '   ');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${L}/u-1`);
    expect(panel().textContent).toContain('Escribe la descripción');
    escribir(campoPorEtiqueta(panel(), 'Descripción'), 'Otra descripción');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const body = m.ctl.expectOne(`${L}/u-1`).request.body;
    expect(body).toEqual({ descripcion: 'Otra descripción', version: 7 });
  });

  it('§8 un identificador repetido a nombre de otro cliente lo explica y remite a «Cambiar propietario»', async () => {
    const m = await montar();
    boton(m.el, 'Editar la unidad AB-123')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/ter/tipos-unidad?pagina=1&tamano=200`)
      .flush(pagina([{ id: 'tu-1', nombre: 'Tipo de prueba' }]));
    await asentar(m.f);
    escribir(campoPorEtiqueta(panel(), 'Identificador'), 'ZZ-999');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${L}/u-1`);
    expect(q.request.body).toEqual({ identificador: 'ZZ-999', version: 7 });
    q.flush(
      {
        codigo: 'ter.unidad.identificador_repetido',
        detalle: {
          existente: { id: 'u-2', propietarioActual: { terceroId: 't-5', nombre: 'Beto Ruiz' } },
          ofreceCambioPropietario: true,
        },
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(panel().querySelector('[data-existente]')?.textContent).toContain('Beto Ruiz');
    expect(panel().textContent).toContain('Cambiar propietario');
    expect(panel().textContent).not.toContain('segunda entrega');
    expect(panel().querySelector('[data-error]')?.textContent).toContain('Ya existe una unidad');
  });

  it('sin tipos de unidad, el formulario lo dice y lleva a crearlos (IT-029 C1)', async () => {
    const m = await montar();
    boton(m.el, 'Nueva unidad')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${API}/ter/tipos-unidad?pagina=1&tamano=200`).flush(pagina([]));
    await asentar(m.f);
    expect(panel().querySelector('[data-sin-tipos]')?.textContent).toContain(
      'no hay tipos de unidad',
    );
    const ruta = TestBed.inject(Router);
    const ir = vi.spyOn(ruta, 'navigate').mockResolvedValue(true);
    boton(panel(), 'Crear tipos de unidad')?.click();
    await asentar(m.f);
    expect(ir).toHaveBeenCalledWith(['/clientes', 'clasificaciones'], {
      queryParams: { vista: 'tipos' },
    });
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });

  it('axe: la lista y el panel de alta', async () => {
    const m = await montar();
    boton(m.el, 'Nueva unidad')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/ter/tipos-unidad?pagina=1&tamano=200`)
      .flush(pagina([{ id: 'tu-1', nombre: 'Tipo' }]));
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('IT-809 (a): al cerrar el cambio de propietario con Esc, mientras relee, la fila y su botón siguen y el foco queda en el botón (conservarFilas en la misma consulta)', async () => {
    const m = await montar();
    // Diseño 2026-12: «Cambiar propietario» está en «Más acciones»; el foco vuelve a ese botón de la fila.
    const abridor = m.el.querySelector('[data-mas-acciones]') as HTMLElement;
    abridor.focus();
    abridor.click();
    await asentar(m.f);
    (document.querySelector('.ui-dialogo [data-cambiar-propietario]') as HTMLElement).click();
    await asentar(m.f);
    panel().dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );
    await asentar(m.f);
    const relectura = m.ctl.expectOne(`${L}?pagina=1&tamano=50&estado=activa`);
    expect(abridor.isConnected, 'con la relectura en vuelo, el botón de la fila ya no está').toBe(
      true,
    );
    expect(m.el.textContent, 'con la relectura en vuelo, la fila ya no se ve').toContain('AB-123');
    expect(document.activeElement).toBe(abridor);
    relectura.flush(pagina([U]));
    await asentar(m.f);
    expect(abridor.isConnected, 'tras la relectura, el botón de la fila ya no está').toBe(true);
    expect(document.activeElement).toBe(abridor);
  });

  it('IT-809 (b): al cambiar el texto de búsqueda, la tabla queda sin las filas anteriores mientras carga', async () => {
    const m = await montar();
    const busqueda = m.el.querySelector('ui-busqueda input') as HTMLInputElement;
    escribir(busqueda, 'AB');
    busqueda.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    await asentar(m.f);
    const pedida = m.ctl.expectOne(`${L}?pagina=1&tamano=50&q=AB&estado=activa`);
    expect(
      m.el.querySelector('[data-mas-acciones]'),
      'con otra consulta en vuelo, las filas anteriores siguen en la tabla',
    ).toBeNull();
    expect(m.el.textContent).not.toContain('AB-123');
    pedida.flush(pagina([]));
    await asentar(m.f);
  });
});
