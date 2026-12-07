import { TestBed } from '@angular/core/testing';
import { esUuidV7 } from '@nucleo/comun/identificadores';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { CONCEPTO_A, configurarInv, elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Requisiciones } from './requisiciones';

// Datos inventados: ningún dato del negocio ni del cliente.
const URL = `${API}/com/requisiciones`;
const LISTA = `${URL}?pagina=1&tamano=50`;
const LINEA = {
  id: 'rl-1',
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  cantidad: 10,
  atendida: 0,
  pendiente: 10,
  fechaRequerida: null,
  nota: null,
};
const REQ = {
  id: 'rq-1',
  folio: 'Q-0001',
  area: 'Almacén de prueba',
  estado: 'registrada',
  lineas: [LINEA],
  solicitante: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  version: 2,
};
const MOTIVOS = `${API}/core/catalogos/motivos`;
const MOTIVO = {
  id: 'mo-9',
  clave: 'M9',
  descripcion: 'Motivo de prueba nueve',
  activo: true,
  tipo: 'cancelacionRequisicion',
  version: 1,
};
const PIDE = ['com.requisicion.registrar', 'cat.producto.consultar'];
const COMPRADOR = ['com.compra.registrar'];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));

describe('Requisiciones (IT-402; SPEC-COM-002 §5.1, FR-COM-006, US-COM-010)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p: string[] = PIDE, filas: object[] = [REQ]) {
    const ctl = configurarInv();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Requisiciones);
    f.detectChanges();
    if (p.includes('com.requisicion.registrar') || p.includes('com.compra.registrar'))
      ctl.expectOne(LISTA).flush(pagina(filas));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
  }

  async function capturar(m: Awaited<ReturnType<typeof montar>>, cantidad: string) {
    boton(m.el, 'Registrar requisición')?.click();
    await m.esperar();
    escribir(panel().querySelector('app-selector-concepto ui-busqueda input'), 'COD');
    await esperarMs(400);
    await m.esperar();
    m.ctl
      .expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=COD`)
      .flush(pagina([CONCEPTO_A], 20));
    await m.esperar();
    await elegirOpcion(
      m.esperar,
      panel().querySelector('app-selector-concepto') as HTMLElement,
      'Producto',
      CONCEPTO_A.codigo,
    );
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), cantidad);
    boton(panel(), 'Agregar producto')?.click();
    await m.esperar();
    m.ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
    await m.esperar();
  }

  it('AC-V1B-01: lista folio, estado y área; la lista no muestra ningún costo y pasa axe', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Q-0001');
    expect(t).toContain('Registrada');
    expect(t).toContain('Almacén de prueba');
    expect(t.toLowerCase()).not.toContain('costo');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin permiso de requisición ni de compra no pide nada y lo dice', async () => {
    const m = await montar(['cat.costo.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para ver requisiciones');
    m.ctl.expectNone((r) => r.url.startsWith(URL));
  });

  it('el comprador sin com.requisicion.registrar ve la lista pero no el alta', async () => {
    const m = await montar(COMPRADOR);
    expect(m.el.textContent).toContain('Q-0001');
    expect(boton(m.el, 'Registrar requisición')).toBeNull();
  });

  it('error de la lista: se dice como error, no como vacío', async () => {
    const ctl = configurarInv();
    await conSesion(ctl, permisos(...PIDE));
    const f = TestBed.createComponent(Requisiciones);
    f.detectChanges();
    ctl.expectOne(LISTA).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-error]')).not.toBeNull();
    expect(f.nativeElement.textContent).not.toContain('No hay requisiciones');
  });

  it('filtra por estado con el valor del servidor', async () => {
    const m = await montar();
    await elegirOpcion(m.esperar, m.el, 'Estado', 'En atención');
    m.ctl.expectOne(`${LISTA}&estado=enAtencion`).flush(pagina([]));
    await m.esperar();
    expect(m.el.textContent).toContain('No hay requisiciones con ese filtro');
  });

  it('AC-V1B-01: sin líneas no se envía; la cantidad con coma se rechaza y pide punto decimal', async () => {
    const m = await montar();
    boton(m.el, 'Registrar requisición')?.click();
    await m.esperar();
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().textContent).toContain('Agrega al menos un producto');
    m.ctl.expectNone(URL);
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '1,5');
    (panel().querySelector('[data-agregar-linea]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().textContent).toContain('punto decimal');
  });

  it('AC-V1B-01: cuerpo exacto sin costos, con identificadores propios e Idempotency-Key; se relee la lista', async () => {
    const m = await montar();
    await capturar(m, '10');
    escribir(campoPorEtiqueta(panel(), 'Área'), 'Almacén de prueba');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    const b = q.request.body as { requisicionId: string; lineas: { lineaId: string }[] };
    expect(b).toEqual({
      requisicionId: expect.any(String),
      area: 'Almacén de prueba',
      lineas: [{ lineaId: expect.any(String), conceptoId: 'c-1', cantidad: 10 }],
    });
    expect(esUuidV7(b.requisicionId) && esUuidV7(b.lineas[0].lineaId)).toBe(true);
    expect(JSON.stringify(b).toLowerCase()).not.toContain('costo');
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(REQ);
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([REQ]));
  });

  it('respuesta perdida: queda congelada y el reintento repite el mismo cuerpo con la misma clave', async () => {
    const m = await montar();
    await capturar(m, '10');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const primero = m.ctl.expectOne(URL);
    const clave = primero.request.headers.get('Idempotency-Key');
    const cuerpo = primero.request.body;
    primero.flush({ codigo: 'x' }, { status: 503, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect((panel().querySelector('[data-registrar]') as HTMLButtonElement).disabled).toBe(true);
    (panel().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await m.esperar();
    const segundo = m.ctl.expectOne(URL);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segundo.request.body).toEqual(cuerpo);
    segundo.flush(REQ);
    await m.esperar();
  });

  it('409 ya registrada: es un éxito y se lee por su identificador', async () => {
    const m = await montar();
    await capturar(m, '10');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    const id = (q.request.body as { requisicionId: string }).requisicionId;
    q.flush({ codigo: 'com.requisicion.ya_registrada', id }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${URL}/${id}`).flush(REQ);
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });

  it('cerrar con la captura sin guardar pide confirmar', async () => {
    const m = await montar();
    await capturar(m, '10');
    (panel().querySelector('[data-cancelar]') as HTMLButtonElement).click();
    await m.esperar();
    expect(document.body.textContent).toContain('Captura sin guardar');
  });
});

describe('Detalle de requisición: cancelar y rechazar (IT-402; SPEC-COM-002 §5.1)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrir(p: string[], req: object = REQ) {
    const ctl = configurarInv();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Requisiciones);
    f.detectChanges();
    ctl.expectOne(LISTA).flush(pagina([REQ]));
    await asentar(f);
    boton(f.nativeElement, 'Ver requisición Q-0001')?.click();
    await asentar(f);
    ctl.expectOne(`${URL}/rq-1`).flush(req);
    await asentar(f);
    return { f, ctl, esperar: () => asentar(f) };
  }

  it('muestra líneas con lo atendido y lo pendiente, sin costos, y pasa axe', async () => {
    const m = await abrir(PIDE);
    const t = panel().textContent ?? '';
    expect(t).toContain('COD-001 · Concepto de prueba uno');
    expect(t).toContain('Pendiente');
    expect(t.toLowerCase()).not.toContain('costo');
    expect(await violacionesAxe(panel())).toEqual([]);
    void m;
  });

  it('quien pidió la cancela con motivo del catálogo; cuerpo exacto con versión y clave', async () => {
    const m = await abrir(PIDE);
    expect(boton(panel(), 'Rechazar requisición')).toBeNull();
    boton(panel(), 'Cancelar requisición')?.click();
    await m.esperar();
    m.ctl
      .expectOne((r) => r.url === MOTIVOS && r.params.get('tipo') === 'cancelacionRequisicion')
      .flush(pagina([MOTIVO], 200));
    await m.esperar();
    (panel().querySelector('[data-confirmar]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().textContent).toContain('Elige el motivo');
    m.ctl.expectNone(`${URL}/rq-1/cancelar`);
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba nueve');
    (panel().querySelector('[data-confirmar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${URL}/rq-1/cancelar`);
    expect(q.request.body).toEqual({ motivoId: 'mo-9', version: 2 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...REQ, estado: 'cancelada', version: 3 });
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([]));
  });

  it('el comprador la rechaza, no la cancela', async () => {
    const m = await abrir(COMPRADOR);
    expect(boton(panel(), 'Cancelar requisición')).toBeNull();
    boton(panel(), 'Rechazar requisición')?.click();
    await m.esperar();
    m.ctl
      .expectOne((r) => r.url === MOTIVOS && r.params.get('tipo') === 'rechazoRequisicion')
      .flush(pagina([{ ...MOTIVO, tipo: 'rechazoRequisicion' }], 200));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba nueve');
    (panel().querySelector('[data-confirmar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${URL}/rq-1/rechazar`);
    expect(q.request.body).toEqual({ motivoId: 'mo-9', version: 2 });
    q.flush({ ...REQ, estado: 'rechazada', version: 3 });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([]));
  });

  it('sin motivos configurados lo dice y no deja confirmar; una requisición en atención no ofrece salidas', async () => {
    const m = await abrir(PIDE);
    boton(panel(), 'Cancelar requisición')?.click();
    await m.esperar();
    m.ctl.expectOne((r) => r.url === MOTIVOS).flush(pagina([], 200));
    await m.esperar();
    expect(panel().querySelector('[data-sin-motivos]')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const n = await abrir(PIDE, { ...REQ, estado: 'enAtencion' });
    expect(boton(panel(), 'Cancelar requisición')).toBeNull();
    void n;
  });

  it('409 de versión: se vuelve a leer y no se reenvía solo', async () => {
    const m = await abrir(PIDE);
    boton(panel(), 'Cancelar requisición')?.click();
    await m.esperar();
    m.ctl.expectOne((r) => r.url === MOTIVOS).flush(pagina([MOTIVO], 200));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba nueve');
    (panel().querySelector('[data-confirmar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${URL}/rq-1/cancelar`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${URL}/rq-1`).flush({ ...REQ, estado: 'enAtencion', version: 3 });
    await m.esperar();
    m.ctl.expectNone(`${URL}/rq-1/cancelar`);
    expect(panel().textContent).toContain('En atención');
    expect(panel().querySelector('[data-releido]')).not.toBeNull();
  });

  it('respuesta perdida de la cancelación: el reintento usa la misma clave y el mismo cuerpo', async () => {
    const m = await abrir(PIDE);
    boton(panel(), 'Cancelar requisición')?.click();
    await m.esperar();
    m.ctl.expectOne((r) => r.url === MOTIVOS).flush(pagina([MOTIVO], 200));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba nueve');
    (panel().querySelector('[data-confirmar]') as HTMLButtonElement).click();
    await m.esperar();
    const a = m.ctl.expectOne(`${URL}/rq-1/cancelar`);
    const clave = a.request.headers.get('Idempotency-Key');
    a.flush({ codigo: 'x' }, { status: 503, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    (panel().querySelector('[data-confirmar]') as HTMLButtonElement).click();
    await m.esperar();
    const b = m.ctl.expectOne(`${URL}/rq-1/cancelar`);
    expect(b.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(b.request.body).toEqual({ motivoId: 'mo-9', version: 2 });
    b.flush({ ...REQ, estado: 'cancelada', version: 3 });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([]));
  });
});
