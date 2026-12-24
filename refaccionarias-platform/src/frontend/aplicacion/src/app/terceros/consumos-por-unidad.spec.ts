import { TestBed } from '@angular/core/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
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
import { elegirOpcion, terceroBuscado } from '../../pruebas/inv';
import { ANA, pagina, permisos } from '../../pruebas/ter-cat';
import { ConsumosPorUnidad } from './consumos-por-unidad';

const CONSUMOS = `${API}/ven/consumos-por-unidad`;
const UNIDADES = `${API}/ter/unidades`;

const BETO = { ...ANA, id: 't-2', nombre: 'Beto Ruiz' };
const U1 = {
  id: 'un-1',
  identificador: 'ECO-01',
  descripcion: 'Unidad ficticia uno',
  estado: 'activa',
};
const U2 = { id: 'un-2', identificador: 'ECO-02', descripcion: null, estado: 'baja' };
const FILA = {
  documentoId: 'doc-1',
  folio: 'A-000777',
  fecha: '2026-11-03',
  unidad: { id: 'un-1', identificador: 'ECO-01', descripcion: 'Copia del documento' },
  total: 150,
  importeDevuelto: 50,
  importe: 100,
  aCredito: false,
  saldoPorPagar: 25.5,
  saldoACredito: null,
};
const respuesta = (datos: object[], totales: object, total = datos.length) => ({
  datos,
  pagina: 1,
  tamano: 50,
  total,
  totales,
});

describe('Consumos por unidad (IT-620; SPEC-VEN-004 §5, FR-VEN-017)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p = ['rep.ventas.consultar', 'ter.tercero.consultar']) {
    const ctl = configurar([], { banderas: { venPos: true, terCat: true } });
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(ConsumosPorUnidad);
    f.detectChanges();
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const esperar = () => asentar(f);
    return { f, ctl, el, esperar };
  }

  type Montaje = Awaited<ReturnType<typeof montar>>;

  async function elegirCliente(m: Montaje, quien = ANA, unidades: object[] = [U1, U2]) {
    const q = await terceroBuscado(m.el, quien.nombre.slice(0, 3), m.esperar, m.ctl);
    expect(q.request.params.get('rol')).toBe('cliente');
    q.flush(pagina([quien], 20));
    await m.esperar();
    await elegirOpcion(m.esperar, m.el, 'Cliente', quien.nombre);
    responderUnidades(m.ctl, quien.id, unidades);
    await m.esperar();
  }

  /** Como el servidor: sin estado trae solo las activas; cada estado se pide aparte. */
  function responderUnidades(
    ctl: HttpTestingController,
    clienteId: string,
    unidades: object[],
    totales?: { activa: number; baja: number },
  ) {
    const pedidas = ctl.match((r) => r.url === UNIDADES);
    expect(pedidas.map((q) => q.request.params.toString()).sort()).toEqual([
      `pagina=1&tamano=50&clienteId=${clienteId}&estado=activa`,
      `pagina=1&tamano=50&clienteId=${clienteId}&estado=baja`,
    ]);
    for (const q of pedidas) {
      const estado = q.request.params.get('estado') ?? 'activa';
      const datos = unidades.filter((u) => (u as { estado: string }).estado === estado);
      const total = totales ? totales[estado as 'activa' | 'baja'] : datos.length;
      q.flush({ datos, pagina: 1, tamano: 50, total });
    }
  }

  async function fechas(m: Montaje, desde: string, hasta: string) {
    escribir(campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)'), desde);
    escribir(campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)'), hasta);
    await m.esperar();
  }

  const consulta = (ctl: HttpTestingController) => ctl.expectOne((r) => r.url === CONSUMOS);

  it('AC FR-VEN-017: sin cliente o sin fechas no consulta y dice qué falta', async () => {
    const m = await montar();
    await fechas(m, '2026-11-01', '2026-11-30');
    m.ctl.expectNone((r) => r.url === CONSUMOS);
    expect(m.el.querySelector('[data-falta-filtro]')?.textContent).toContain('Elige un cliente');
    await elegirCliente(m);
    consulta(m.ctl).flush(respuesta([], { documentos: 0, importe: 0 }));
    await fechas(m, '', '2026-11-30');
    m.ctl.expectNone((r) => r.url === CONSUMOS);
    expect(m.el.querySelector('[data-falta-filtro]')?.textContent).toContain('AAAA-MM-DD');
  });

  it('«Hasta» anterior a «Desde» o mal escrita no consulta y lo dice en su campo', async () => {
    const m = await montar();
    await elegirCliente(m);
    await fechas(m, '2026-11-30', '2026-11-01');
    m.ctl.expectNone((r) => r.url === CONSUMOS);
    expect(m.el.textContent).toContain('No puede ser anterior a «Desde».');
    await fechas(m, '2026-11-30', '30/11/2026');
    m.ctl.expectNone((r) => r.url === CONSUMOS);
    expect(m.el.textContent).toContain('Escribe la fecha como AAAA-MM-DD.');
    await fechas(m, '2026-11-30', '2026-11-30');
    expect(consulta(m.ctl).request.params.get('hasta')).toBe('2026-11-30');
  });

  it('consulta exacta; la fila muestra la copia de la unidad, un saldo a crédito nulo vacío y los totales del servidor', async () => {
    const m = await montar();
    await elegirCliente(m);
    await fechas(m, '2026-11-01', '2026-11-30');
    const q = consulta(m.ctl);
    expect(q.request.params.toString()).toBe(
      'pagina=1&tamano=50&clienteId=t-1&desde=2026-11-01&hasta=2026-11-30',
    );
    q.flush(
      respuesta([FILA, { ...FILA, documentoId: 'doc-2', folio: 'A-000778', saldoACredito: 0 }], {
        documentos: 7,
        importe: 1234.5,
      }),
    );
    await m.esperar();
    const filas = Array.from(m.el.querySelectorAll('[role="row"]')).slice(1);
    const celdas = (i: number) =>
      Array.from(filas[i].querySelectorAll('[role="cell"], [role="gridcell"], td')).map((c) =>
        (c.textContent ?? '').trim(),
      );
    expect(celdas(0)).toEqual([
      'A-000777',
      '2026-11-03',
      'ECO-01 · Copia del documento',
      '$150.00',
      '$50.00',
      '$100.00',
      '$25.50',
      '',
    ]);
    expect(celdas(1)[7]).toBe('$0.00');
    // Los totales son los del filtro, no la suma de la página (que daría 2 y $200.00).
    expect(m.el.querySelector('[data-total-documentos]')?.textContent?.trim()).toBe('7');
    expect(m.el.querySelector('[data-total-importe]')?.textContent?.trim()).toBe('$1,234.50');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('D2: el selector ofrece también las unidades dadas de baja y la elegida viaja como unidadId', async () => {
    const m = await montar();
    await elegirCliente(m);
    await fechas(m, '2026-11-01', '2026-11-30');
    consulta(m.ctl).flush(respuesta([], { documentos: 0, importe: 0 }));
    await m.esperar();
    await elegirOpcion(m.esperar, m.el, 'Unidad', 'ECO-02 (dada de baja)');
    expect(consulta(m.ctl).request.params.get('unidadId')).toBe('un-2');
  });

  it('cambiar de cliente vacía la unidad, los resultados y los totales', async () => {
    const m = await montar();
    await elegirCliente(m);
    await fechas(m, '2026-11-01', '2026-11-30');
    consulta(m.ctl).flush(respuesta([FILA], { documentos: 1, importe: 100 }));
    await m.esperar();
    await elegirOpcion(m.esperar, m.el, 'Unidad', 'ECO-01');
    consulta(m.ctl).flush(respuesta([FILA], { documentos: 1, importe: 100 }));
    await m.esperar();
    expect(m.el.querySelector('[data-totales]')).not.toBeNull();

    (await terceroBuscado(m.el, 'Bet', m.esperar, m.ctl)).flush(pagina([BETO], 20));
    await m.esperar();
    await elegirOpcion(m.esperar, m.el, 'Cliente', 'Beto Ruiz');
    const nueva = consulta(m.ctl);
    expect(nueva.request.params.get('clienteId')).toBe('t-2');
    expect(nueva.request.params.has('unidadId')).toBe(false);
    // Mientras llega la respuesta, nada del cliente anterior.
    expect(m.el.querySelector('[data-totales]')).toBeNull();
    expect(m.el.textContent).not.toContain('A-000777');
    responderUnidades(m.ctl, 't-2', []);
    await m.esperar();
    expect(m.el.textContent).not.toContain('ECO-01');
    nueva.flush(respuesta([], { documentos: 0, importe: 0 }));
  });

  it('una respuesta vieja no pisa a la nueva (filas ni totales)', async () => {
    const m = await montar();
    await elegirCliente(m);
    await fechas(m, '2026-11-01', '2026-11-30');
    const vieja = consulta(m.ctl);
    await fechas(m, '2026-11-01', '2026-11-15');
    const nueva = consulta(m.ctl);
    nueva.flush(respuesta([FILA], { documentos: 1, importe: 100 }));
    await m.esperar();
    vieja.flush(
      respuesta([{ ...FILA, documentoId: 'doc-9', folio: 'VIEJO-1' }], {
        documentos: 99,
        importe: 9999,
      }),
    );
    await m.esperar();
    expect(m.el.textContent).not.toContain('VIEJO-1');
    expect(m.el.querySelector('[data-total-documentos]')?.textContent?.trim()).toBe('1');
  });

  it('cambiar de página conserva los filtros y los totales del filtro', async () => {
    const m = await montar();
    await elegirCliente(m);
    await fechas(m, '2026-11-01', '2026-11-30');
    await elegirOpcion(m.esperar, m.el, 'Unidad', 'ECO-01');
    m.ctl
      .match((r) => r.url === CONSUMOS)
      .forEach((r) => r.flush(respuesta([FILA], { documentos: 120, importe: 5000 }, 120)));
    await m.esperar();
    boton(m.el, 'Siguiente')?.click();
    await m.esperar();
    const q = consulta(m.ctl);
    expect(q.request.params.toString()).toBe(
      'pagina=2&tamano=50&clienteId=t-1&unidadId=un-1&desde=2026-11-01&hasta=2026-11-30',
    );
    expect(m.el.querySelector('[data-total-documentos]')?.textContent?.trim()).toBe('120');
    q.flush({ ...respuesta([FILA], { documentos: 120, importe: 5000 }, 120), pagina: 2 });
  });

  it('un error del servidor se dice en su lugar, sin totales', async () => {
    const m = await montar();
    await elegirCliente(m);
    await fechas(m, '2026-11-01', '2026-11-30');
    consulta(m.ctl).flush(
      { codigo: 'core.datos_invalidos', detalle: [] },
      { status: 422, statusText: 'x' },
    );
    await m.esperar();
    expect(m.el.querySelector('[data-error]')?.textContent).toContain('Revisa los datos');
    expect(m.el.querySelector('[data-totales]')).toBeNull();
  });

  it('sin rep.ventas.consultar no consulta y lo dice', async () => {
    const m = await montar(['ter.tercero.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para consultar las ventas');
    m.ctl.expectNone((r) => r.url === CONSUMOS);
  });

  it('D4: sin ter.tercero.consultar dice qué permiso falta para elegir cliente', async () => {
    const m = await montar(['rep.ventas.consultar']);
    expect(m.el.querySelector('ui-busqueda')).toBeNull();
    expect(m.el.querySelector('[data-sin-permiso-clientes]')?.textContent).toContain(
      'ter.tercero.consultar',
    );
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('diseño 2026-12: el cliente es un solo combo; para consultar se puede elegir uno bloqueado o inactivo', async () => {
    const m = await montar();
    expect(m.el.querySelector('ui-busqueda')).toBeNull();
    const BLOQUEADA = { ...ANA, id: 't-9', nombre: 'Carla Bloqueada', bloqueadoVentas: true };
    const q = await terceroBuscado(m.el, 'Car', m.esperar, m.ctl);
    expect(q.request.params.get('rol')).toBe('cliente');
    expect(q.request.params.has('estado')).toBe(false);
    q.flush(pagina([BLOQUEADA], 20));
    await m.esperar();
    await elegirOpcion(m.esperar, m.el, 'Cliente', 'Carla Bloqueada · bloqueado');
    responderUnidades(m.ctl, 't-9', []);
    await m.esperar();
    await fechas(m, '2026-11-01', '2026-11-30');
    expect(consulta(m.ctl).request.params.get('clienteId')).toBe('t-9');
  });

  it('D2: une activas y dadas de baja; si el total de las dos pasa de lo traído lo dice', async () => {
    const m = await montar();
    (await terceroBuscado(m.el, 'Ana', m.esperar, m.ctl)).flush(pagina([ANA], 20));
    await m.esperar();
    await elegirOpcion(m.esperar, m.el, 'Cliente', ANA.nombre);
    responderUnidades(m.ctl, 't-1', [U1, U2], { activa: 1, baja: 60 });
    await m.esperar();
    expect(m.el.querySelector('[data-mas-unidades]')).not.toBeNull();
    await elegirOpcion(m.esperar, m.el, 'Unidad', 'ECO-01');
  });

  it('D2: si falla una de las dos lecturas de unidades se dice', async () => {
    const m = await montar();
    (await terceroBuscado(m.el, 'Ana', m.esperar, m.ctl)).flush(pagina([ANA], 20));
    await m.esperar();
    await elegirOpcion(m.esperar, m.el, 'Cliente', ANA.nombre);
    for (const q of m.ctl.match((r) => r.url === UNIDADES)) {
      if (q.request.params.get('estado') === 'baja') q.flush({}, { status: 500, statusText: 'x' });
      else q.flush(pagina([U1]));
    }
    await m.esperar();
    expect(m.el.querySelector('[data-error-unidades]')?.textContent).toContain(
      'No se pudieron consultar las unidades.',
    );
  });
});
