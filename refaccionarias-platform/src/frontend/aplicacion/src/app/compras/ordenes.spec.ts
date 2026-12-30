import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { esUuidV7 } from '@nucleo/comun/identificadores';
import { NotificacionServicio, SuperposicionServicio } from '@ui';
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
import {
  CONCEPTO_A,
  atender428,
  configurarInv,
  elegirOpcion,
  solicitud428,
} from '../../pruebas/inv';
import { ANA, pagina, permisos } from '../../pruebas/ter-cat';
import { htmlDeOrden } from './orden-impresion';
import type { Orden } from './orden.servicio';
import { Ordenes } from './ordenes';

// Datos inventados: ningún dato del negocio ni del cliente.
const URL = `${API}/com/ordenes`;
const LISTA = `${URL}?pagina=1&tamano=50`;
const REQUISICIONES = `${API}/com/requisiciones?pagina=1&tamano=50&pendientes=true`;
const COTIZACIONES = `${API}/com/cotizaciones-proveedor?pagina=1&tamano=50&vigentes=true`;
const MOTIVOS = `${API}/core/catalogos/motivos`;
const LINEA = {
  id: 'ol-1',
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  cantidad: 10,
  recibida: 0,
  pendiente: 10,
  requisicionLineaId: null,
  cotizacionLineaId: null,
  costoUnitario: 100,
  importe: 1000,
};
const ORDEN = {
  id: 'or-1',
  folio: 'P-0001',
  estado: 'borrador',
  estadoRecepcion: null,
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  cotizacionId: null,
  almacenId: null,
  fechaEntregaEsperada: null,
  observaciones: null,
  moneda: 'MXN',
  lineas: [LINEA],
  autorizacion: null,
  compraId: null,
  compraFolio: null,
  motivo: null,
  version: 2,
  creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  importeTotal: 1000,
};
const AUTORIZADA = {
  ...ORDEN,
  estado: 'autorizada',
  version: 3,
  autorizacion: {
    id: null,
    autorizadoPor: { id: 'u-2', nombre: 'Gerente de prueba' },
    fecha: '2026-12-01T11:00:00-06:00',
  },
};
const ENVIADA = {
  ...AUTORIZADA,
  estado: 'enviada',
  estadoRecepcion: 'sinRecibir',
  compraId: 'cp-1',
  compraFolio: 'C-0001',
  version: 4,
};
const PARCIAL = {
  ...ENVIADA,
  estadoRecepcion: 'parcial',
  lineas: [{ ...LINEA, recibida: 6, pendiente: 4 }],
};
const PROVEEDOR = { ...ANA, id: 'pv-1', nombre: 'Proveedor de prueba', roles: ['proveedor'] };
const REQ = {
  id: 'rq-1',
  folio: 'Q-0001',
  area: null,
  estado: 'registrada',
  lineas: [
    {
      id: 'rl-1',
      conceptoId: 'c-1',
      codigo: 'COD-001',
      nombre: 'Concepto de prueba uno',
      cantidad: 5,
      atendida: 0,
      pendiente: 5,
      fechaRequerida: null,
      nota: null,
    },
    {
      id: 'rl-2',
      conceptoId: 'c-2',
      codigo: 'COD-002',
      nombre: 'Concepto de prueba dos',
      cantidad: 3,
      atendida: 3,
      pendiente: 0,
      fechaRequerida: null,
      nota: null,
    },
    {
      id: 'rl-3',
      conceptoId: 'c-3',
      codigo: 'COD-003',
      nombre: 'Concepto de prueba tres',
      cantidad: 1,
      atendida: 0,
      pendiente: 1,
      fechaRequerida: null,
      nota: null,
    },
  ],
  solicitante: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  version: 1,
};
const COTIZACION = {
  id: 'ct-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  requisicionId: 'rq-1',
  referenciaProveedor: 'REF-1',
  fecha: '2026-12-01',
  vigenteHasta: '2026-12-31',
  plazoEntregaDias: 5,
  moneda: 'MXN',
  descartada: false,
  vencida: false,
  lineas: [
    {
      id: 'cl-1',
      conceptoId: 'c-1',
      codigo: 'COD-001',
      nombre: 'Concepto de prueba uno',
      cantidad: 5,
      requisicionLineaId: 'rl-1',
      costoUnitario: 12.5,
    },
  ],
  registro: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  version: 1,
};
const MOTIVO = (tipo: string) => ({
  id: 'mo-9',
  clave: 'M9',
  descripcion: 'Motivo de prueba nueve',
  activo: true,
  tipo,
  version: 1,
});
const TODOS = [
  'com.compra.registrar',
  'cat.costo.consultar',
  'cat.producto.consultar',
  'ter.tercero.consultar',
];
const SIN_COSTO = ['com.compra.registrar'];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const pulsar = (el: Element | null) => (el as HTMLButtonElement).click();

type Montaje = Awaited<ReturnType<typeof montar>>;

async function montar(p: string[] = TODOS, filas: object[] = [ORDEN], con428 = false) {
  const ctl = configurarInv(con428);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Ordenes);
  f.detectChanges();
  if (p.includes('com.compra.registrar')) ctl.expectOne(LISTA).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
}

describe('Órdenes de compra: lista (IT-409; SPEC-COM-002 §5.3, US-COM-012)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista folio, proveedor, estado e importe; pasa axe', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('P-0001');
    expect(t).toContain('Proveedor de prueba');
    expect(t).toContain('Borrador');
    expect(t).toContain('$1,000.00');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin cat.costo.consultar no hay importes ni alta', async () => {
    const m = await montar(SIN_COSTO, [{ ...ORDEN, importeTotal: undefined }]);
    expect(m.el.textContent).toContain('P-0001');
    expect(m.el.textContent).not.toContain('Importe sin impuestos');
    expect(boton(m.el, 'Crear orden')).toBeNull();
  });

  it('sin com.compra.registrar no pide nada y lo dice', async () => {
    const m = await montar(['cat.costo.consultar']);
    expect(m.el.textContent).toContain('No tiene permiso para ver órdenes de compra');
    m.ctl.expectNone((r) => r.url.startsWith(URL));
  });

  it('error de la lista: se dice como error, no como vacío', async () => {
    const ctl = configurarInv();
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(Ordenes);
    f.detectChanges();
    ctl.expectOne(LISTA).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-error]')).not.toBeNull();
    expect(f.nativeElement.textContent).not.toContain('No hay órdenes');
  });

  it('filtra por estado con el valor del servidor', async () => {
    const m = await montar();
    await elegirOpcion(m.esperar, m.el, 'Estado', 'Enviada');
    m.ctl.expectOne(`${LISTA}&estado=enviada`).flush(pagina([]));
    await m.esperar();
    expect(m.el.textContent).toContain('No hay órdenes con ese filtro');
  });
});

describe('Órdenes de compra: alta (IT-409; SPEC-COM-002 §5.3, FR-COM-008)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrirAlta(m: Montaje) {
    boton(m.el, 'Crear orden')?.click();
    await m.esperar();
  }

  async function elegirProveedor(m: Montaje) {
    escribir(panel().querySelector('app-selector-tercero ui-busqueda input'), 'Prov');
    await esperarMs(400);
    await m.esperar();
    m.ctl
      .expectOne((r) => r.url === `${API}/ter/terceros` && r.params.get('q') === 'Prov')
      .flush(pagina([PROVEEDOR], 20));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Proveedor', 'Proveedor de prueba');
  }

  async function desdeRequisicion(m: Montaje) {
    await elegirOpcion(m.esperar, panel(), 'Origen', 'Desde una requisición');
    m.ctl.expectOne(REQUISICIONES).flush(pagina([REQ]));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Requisición', 'Q-0001');
    m.ctl.expectOne(`${API}/com/requisiciones/rq-1`).flush(REQ);
    await m.esperar();
  }

  const entradas = (nombre: 'data-cantidad' | 'data-costo') =>
    Array.from(panel().querySelectorAll(`[${nombre}]`)) as HTMLInputElement[];

  async function agregarLinea(m: Montaje, cant: string, costo: string) {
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
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), cant);
    escribir(campoPorEtiqueta(panel(), 'Costo unitario'), costo);
    boton(panel(), 'Agregar producto')?.click();
    await m.esperar();
    m.ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
    await m.esperar();
  }

  it('sin cat.costo.consultar no se ofrece el alta', async () => {
    const m = await montar(SIN_COSTO);
    expect(boton(m.el, 'Crear orden')).toBeNull();
  });

  it('en blanco: cuerpo exacto con identificadores propios e Idempotency-Key; se relee la lista; axe', async () => {
    const m = await montar();
    await abrirAlta(m);
    expect(await violacionesAxe(panel())).toEqual([]);
    await elegirProveedor(m);
    await agregarLinea(m, '10', '100.5');
    escribir(campoPorEtiqueta(panel(), 'Observaciones'), 'Nota de prueba');
    escribir(campoPorEtiqueta(panel(), 'Fecha de entrega esperada'), '2026-12-20');
    expect(panel().querySelector('[data-total]')?.textContent).toContain('$1,005.00');
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    const b = q.request.body as { ordenId: string; lineas: { lineaId: string }[] };
    expect(b).toEqual({
      ordenId: expect.any(String),
      proveedorId: 'pv-1',
      fechaEntregaEsperada: '2026-12-20',
      observaciones: 'Nota de prueba',
      lineas: [
        { lineaId: expect.any(String), conceptoId: 'c-1', cantidad: 10, costoUnitario: 100.5 },
      ],
    });
    expect(esUuidV7(b.ordenId) && esUuidV7(b.lineas[0].lineaId)).toBe(true);
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(ORDEN);
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([ORDEN]));
  });

  it('sin proveedor ni líneas no se envía; la coma en el costo se rechaza', async () => {
    const m = await montar();
    await abrirAlta(m);
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    expect(panel().textContent).toContain('Elija el proveedor');
    expect(panel().textContent).toContain('Agregue al menos un producto');
    m.ctl.expectNone(URL);
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '1');
    escribir(campoPorEtiqueta(panel(), 'Costo unitario'), '1,5');
    pulsar(panel().querySelector('[data-agregar-linea]'));
    await m.esperar();
    expect(panel().textContent).toContain('punto decimal');
  });

  it('desde requisición: precarga solo lo pendiente, cita requisicionLineaId y suma 0.1 + 0.2 sin error de coma flotante', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await desdeRequisicion(m);
    expect(panel().querySelectorAll('[data-linea]').length).toBe(2);
    expect(panel().textContent).not.toContain('COD-002');
    const [c1, c2] = entradas('data-costo');
    const [n1, n2] = entradas('data-cantidad');
    escribir(n1, '1');
    escribir(n2, '1');
    escribir(c1, '0.1');
    escribir(c2, '0.2');
    await m.esperar();
    expect(panel().querySelector('[data-total]')?.textContent).toContain('$0.30');
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    expect(q.request.body).toEqual({
      ordenId: expect.any(String),
      proveedorId: 'pv-1',
      lineas: [
        {
          lineaId: expect.any(String),
          conceptoId: 'c-1',
          cantidad: 1,
          costoUnitario: 0.1,
          requisicionLineaId: 'rl-1',
        },
        {
          lineaId: expect.any(String),
          conceptoId: 'c-3',
          cantidad: 1,
          costoUnitario: 0.2,
          requisicionLineaId: 'rl-3',
        },
      ],
    });
    q.flush(ORDEN);
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([ORDEN]));
  });

  it('el importe de cada línea se redondea a centavos y el total es la suma de esos importes (no float)', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await desdeRequisicion(m);
    const [c1, c2] = entradas('data-costo');
    const [n1, n2] = entradas('data-cantidad');
    // 1 × 0.005 = 0.005 → $0.01 por línea (mitad hacia arriba); con coma flotante la suma sería 0.01.
    escribir(n1, '1');
    escribir(n2, '1');
    escribir(c1, '0.005');
    escribir(c2, '0.005');
    await m.esperar();
    const importes = Array.from(panel().querySelectorAll('[data-importe-linea]')).map((e) =>
      e.textContent?.trim(),
    );
    expect(importes).toEqual(['$0.01', '$0.01']);
    expect(panel().querySelector('[data-total]')?.textContent).toContain('$0.02');
    // 3 × 0.07 = 0.21 por línea: dos líneas suman 0.42.
    escribir(n1, '3');
    escribir(c1, '0.07');
    escribir(n2, '3');
    escribir(c2, '0.07');
    await m.esperar();
    expect(panel().querySelector('[data-total]')?.textContent).toContain('$0.42');
  });

  it('teclado: Enter en un campo no envía la orden y los controles de línea se alcanzan por foco', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await desdeRequisicion(m);
    const obs = campoPorEtiqueta(panel(), 'Observaciones') as HTMLInputElement;
    obs.focus();
    obs.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }),
    );
    await m.esperar();
    m.ctl.expectNone(URL);
    const costo = entradas('data-costo')[0];
    costo.focus();
    expect(document.activeElement).toBe(costo);
    expect(costo.getAttribute('aria-label')).toContain('Costo unitario de COD-001');
    expect(await violacionesAxe(panel())).toEqual([]);
  });

  it('desde requisición: un costo vacío o con coma en una línea no deja enviar', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await desdeRequisicion(m);
    const [c1, c2] = entradas('data-costo');
    escribir(c1, '1,5');
    escribir(c2, '2');
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    m.ctl.expectNone(URL);
    expect(panel().querySelector('[data-error-linea]')?.textContent).toContain('punto decimal');
  });

  it('desde cotización: fija el proveedor, cita cotizacionId y ambos ids de línea con el costo cotizado', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirOpcion(m.esperar, panel(), 'Origen', 'Desde una cotización');
    m.ctl.expectOne(COTIZACIONES).flush(pagina([COTIZACION]));
    await m.esperar();
    await elegirOpcion(
      m.esperar,
      panel(),
      'Cotización',
      'Proveedor de prueba · 2026-12-01 · REF-1',
    );
    m.ctl.expectOne(`${API}/com/cotizaciones-proveedor/ct-1`).flush(COTIZACION);
    await m.esperar();
    expect(panel().querySelector('[data-proveedor-fijo]')?.textContent).toContain(
      'Proveedor de prueba',
    );
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    expect(q.request.body).toEqual({
      ordenId: expect.any(String),
      proveedorId: 'pv-1',
      cotizacionId: 'ct-1',
      lineas: [
        {
          lineaId: expect.any(String),
          conceptoId: 'c-1',
          cantidad: 5,
          costoUnitario: 12.5,
          requisicionLineaId: 'rl-1',
          cotizacionLineaId: 'cl-1',
        },
      ],
    });
    q.flush(ORDEN);
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([ORDEN]));
  });

  it('respuesta perdida: queda congelada y el reintento repite el mismo cuerpo con la misma clave', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await agregarLinea(m, '10', '100');
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const primero = m.ctl.expectOne(URL);
    const clave = primero.request.headers.get('Idempotency-Key');
    const cuerpo = primero.request.body;
    primero.flush({ codigo: 'x' }, { status: 503, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect((panel().querySelector('[data-registrar]') as HTMLButtonElement).disabled).toBe(true);
    pulsar(panel().querySelector('[data-reintentar]'));
    await m.esperar();
    const segundo = m.ctl.expectOne(URL);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segundo.request.body).toEqual(cuerpo);
    segundo.flush(ORDEN);
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([ORDEN]));
  });

  it('409 ya registrada: es un éxito y se lee por su identificador', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await agregarLinea(m, '10', '100');
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    const id = (q.request.body as { ordenId: string }).ordenId;
    q.flush({ codigo: 'com.orden.ya_registrada', id }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${URL}/${id}`).flush(ORDEN);
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([ORDEN]));
  });

  it('cerrar con el envío en vuelo pide confirmación; con la captura sin guardar también', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await agregarLinea(m, '10', '100');
    pulsar(panel().querySelector('[data-cancelar]'));
    await m.esperar();
    expect(document.body.textContent).toContain('Captura sin guardar');
    boton(document.body, 'Salir y descartar')?.click();
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([ORDEN]));
  });

  it('cerrado en vuelo y terminada la sesión, la respuesta tardía no avisa', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await agregarLinea(m, '10', '100');
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    pulsar(panel().querySelector('[data-cancelar]'));
    await m.esperar();
    expect(document.body.textContent).toContain('Orden sin confirmar');
    boton(document.body, 'Cerrar sin confirmar')?.click();
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([]));
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    const mostrar = vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar');
    if (!q.cancelled) q.flush(ORDEN);
    await m.esperar();
    expect(mostrar).not.toHaveBeenCalled();
    m.ctl.match(() => true);
  });
});

describe('Órdenes de compra: detalle y acciones (IT-409; AC-V1B-04 a 08)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrir(
    orden: object = ORDEN,
    p: string[] = TODOS,
    con428 = false,
  ): Promise<Montaje> {
    const m = await montar(p, [orden], con428);
    boton(m.el, 'Ver orden P-0001')?.click();
    await m.esperar();
    m.ctl.expectOne(`${URL}/or-1`).flush(orden);
    await m.esperar();
    return m;
  }

  async function conMotivo(m: Montaje, tipo: string) {
    m.ctl
      .expectOne((r) => r.url === MOTIVOS && r.params.get('tipo') === tipo)
      .flush(pagina([MOTIVO(tipo)], 200));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba nueve');
  }

  it('muestra líneas con recibido y pendiente, importes y total; pasa axe', async () => {
    await abrir(PARCIAL);
    const t = panel().textContent ?? '';
    expect(t).toContain('COD-001 · Concepto de prueba uno');
    expect(t).toContain('Recibida en parte');
    expect(t).toContain('C-0001');
    expect(t).toContain('$1,000.00');
    expect(t).toContain('provisional: pendiente de dato');
    expect(await violacionesAxe(panel())).toEqual([]);
  });

  it('sin cat.costo.consultar no hay importes ni confirmar', async () => {
    const o = {
      ...ORDEN,
      importeTotal: undefined,
      lineas: [{ ...LINEA, costoUnitario: undefined, importe: undefined }],
    };
    await abrir(o, SIN_COSTO);
    expect(panel().textContent).not.toContain('Importe total');
    expect(panel().textContent).not.toContain('$100.0000');
    expect(boton(panel(), 'Confirmar la orden')).toBeNull();
    expect(boton(panel(), 'Cancelar la orden')).not.toBeNull();
  });

  it('AC-V1B-04: confirmar manda la versión con clave y deja la orden autorizada con su autorizador', async () => {
    const m = await abrir();
    boton(panel(), 'Confirmar la orden')?.click();
    await m.esperar();
    expect(panel().textContent).toContain('límite de autorización');
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    const q = m.ctl.expectOne(`${URL}/or-1/confirmar`);
    expect(q.request.body).toEqual({ version: 2 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(AUTORIZADA);
    await m.esperar();
    expect(panel().querySelector('[data-autorizacion]')?.textContent).toContain(
      'Gerente de prueba',
    );
    expect(panel().textContent).toContain('Autorizada');
    expect(boton(panel(), 'Enviar la orden')).not.toBeNull();
  });

  it('AC-V1B-05: el 428 abre el diálogo y el reenvío lleva autorizacionId y la misma clave', async () => {
    const m = await abrir(ORDEN, TODOS, true);
    boton(panel(), 'Confirmar la orden')?.click();
    await m.esperar();
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    const { clave, cuerpoOriginal, reenvio } = await atender428(m.ctl, `${URL}/or-1/confirmar`, {
      ...solicitud428('com.compra.autorizar', 4800, 'importe'),
      documentoTipo: 'com.orden',
    });
    expect(cuerpoOriginal).toEqual({ version: 2 });
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(reenvio.request.body).toEqual({ version: 2, autorizacionId: 'sol-1' });
    reenvio.flush(AUTORIZADA);
    await m.esperar();
    expect(panel().textContent).toContain('Autorizada');
  });

  it('AC-V1B-06: una autorización que ya no vale se explica en su lugar y la orden sigue en borrador', async () => {
    const m = await abrir();
    boton(panel(), 'Confirmar la orden')?.click();
    await m.esperar();
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    m.ctl
      .expectOne(`${URL}/or-1/confirmar`)
      .flush({ codigo: 'core.autorizacion.no_valida' }, { status: 422, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('ya no vale');
    expect(panel().textContent).toContain('Borrador');
  });

  it('respuesta perdida de confirmar: el reintento usa la misma clave y el mismo cuerpo', async () => {
    const m = await abrir();
    boton(panel(), 'Confirmar la orden')?.click();
    await m.esperar();
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    const a = m.ctl.expectOne(`${URL}/or-1/confirmar`);
    const clave = a.request.headers.get('Idempotency-Key');
    a.flush({ codigo: 'x' }, { status: 503, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    const b = m.ctl.expectOne(`${URL}/or-1/confirmar`);
    expect(b.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(b.request.body).toEqual({ version: 2 });
    b.flush(AUTORIZADA);
    await m.esperar();
  });

  it('AC-V1B-07: enviar manda la versión y muestra el folio de la compra que nace', async () => {
    const m = await abrir(AUTORIZADA);
    expect(boton(panel(), 'Confirmar la orden')).toBeNull();
    boton(panel(), 'Enviar la orden')?.click();
    await m.esperar();
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    const q = m.ctl.expectOne(`${URL}/or-1/enviar`);
    expect(q.request.body).toEqual({ version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(ENVIADA);
    await m.esperar();
    expect(panel().querySelector('[data-compra]')?.textContent).toContain('C-0001');
    expect(boton(panel(), 'Enviar la orden')).toBeNull();
  });

  it('repetir enviar (422 de estado) vuelve a leer y no reenvía', async () => {
    const m = await abrir(AUTORIZADA);
    boton(panel(), 'Enviar la orden')?.click();
    await m.esperar();
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    m.ctl
      .expectOne(`${URL}/or-1/enviar`)
      .flush(
        { codigo: 'com.orden.estado_no_valido', compraId: 'cp-1' },
        { status: 422, statusText: 'x' },
      );
    await m.esperar();
    m.ctl.expectOne(`${URL}/or-1`).flush(ENVIADA);
    await m.esperar();
    m.ctl.expectNone(`${URL}/or-1/enviar`);
    expect(panel().querySelector('[data-releido]')).not.toBeNull();
    expect(panel().textContent).toContain('Enviada');
  });

  it('409 de versión: se vuelve a leer y no se reenvía solo', async () => {
    const m = await abrir();
    boton(panel(), 'Confirmar la orden')?.click();
    await m.esperar();
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    m.ctl
      .expectOne(`${URL}/or-1/confirmar`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${URL}/or-1`).flush({ ...AUTORIZADA, version: 5 });
    await m.esperar();
    m.ctl.expectNone(`${URL}/or-1/confirmar`);
    expect(panel().textContent).toContain('Autorizada');
  });

  it('AC-V1B-08: la orden recibida en parte ofrece cerrar, no cancelar; cerrar pide motivo de cierreOrden', async () => {
    const m = await abrir(PARCIAL);
    expect(boton(panel(), 'Cancelar la orden')).toBeNull();
    boton(panel(), 'Cerrar la orden')?.click();
    await m.esperar();
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    expect(panel().textContent).toContain('Elija el motivo');
    m.ctl.expectNone(`${URL}/or-1/cerrar`);
    await conMotivo(m, 'cierreOrden');
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    const q = m.ctl.expectOne(`${URL}/or-1/cerrar`);
    expect(q.request.body).toEqual({ motivoId: 'mo-9', version: 4 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...PARCIAL, estado: 'cerrada', version: 5 });
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([]));
  });

  it('cancelar pide motivo de cancelacionOrden y manda su cuerpo; una enviada con recepciones no lo ofrece', async () => {
    const m = await abrir(ENVIADA);
    boton(panel(), 'Cancelar la orden')?.click();
    await m.esperar();
    await conMotivo(m, 'cancelacionOrden');
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    const q = m.ctl.expectOne(`${URL}/or-1/cancelar`);
    expect(q.request.body).toEqual({ motivoId: 'mo-9', version: 4 });
    q.flush({ ...ENVIADA, estado: 'cancelada', version: 5 });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([]));
    limpiar();
    TestBed.resetTestingModule();
    await abrir(PARCIAL);
    expect(boton(panel(), 'Cancelar la orden')).toBeNull();
  });

  it('sin motivos configurados lo dice', async () => {
    const m = await abrir();
    boton(panel(), 'Cancelar la orden')?.click();
    await m.esperar();
    m.ctl.expectOne((r) => r.url === MOTIVOS).flush(pagina([], 200));
    await m.esperar();
    expect(panel().querySelector('[data-sin-motivos]')).not.toBeNull();
  });

  it('imprimir no cambia la orden ni pide nada al servidor', async () => {
    const m = await abrir(ENVIADA);
    const imprimir = vi.fn();
    const marcos = vi.spyOn(document, 'createElement');
    boton(panel(), 'Imprimir')?.click();
    await m.esperar();
    const marco = marcos.mock.results
      .map((r) => r.value)
      .find((e) => e instanceof HTMLIFrameElement) as HTMLIFrameElement | undefined;
    expect(marco).toBeDefined();
    expect(marco?.contentDocument?.body.textContent ?? '').toContain('P-0001');
    expect(marco?.contentDocument?.body.textContent ?? '').toContain('Proveedor de prueba');
    void imprimir;
    m.ctl.expectNone((r) => r.method !== 'GET');
  });

  // IT-1248 (AC-6, AC-8): la orden sale siempre en Tamaño Carta, con `@page` explícito; sin costos del servidor no hay importes.
  const CARTA = '@page{size:letter;margin:12mm}';

  it('imprime en Tamaño Carta con costos y total cuando el servidor los mandó', async () => {
    const m = await abrir(ENVIADA);
    const marcos = vi.spyOn(document, 'createElement');
    boton(panel(), 'Imprimir')?.click();
    await m.esperar();
    const marco = marcos.mock.results
      .map((r) => r.value)
      .find((e) => e instanceof HTMLIFrameElement) as HTMLIFrameElement | undefined;
    marcos.mockRestore();
    const doc = marco?.contentDocument;
    expect(doc?.querySelector('style')?.textContent ?? '').toContain(CARTA);
    const texto = doc?.body.textContent ?? '';
    expect(texto).toContain('Costo unitario');
    expect(texto).toContain('Total sin impuestos');
  });

  it('una falla al imprimir muestra el aviso y no toca la orden', async () => {
    const m = await abrir(ENVIADA);
    const mostrar = vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar');
    const original = document.createElement.bind(document);
    const marcos = vi
      .spyOn(document, 'createElement')
      .mockImplementation((t: string, o?: ElementCreationOptions) => {
        if (t === 'iframe') throw new Error('sin marco');
        return original(t, o);
      });
    boton(panel(), 'Imprimir')?.click();
    marcos.mockRestore();
    await m.esperar();
    expect(mostrar).toHaveBeenCalledWith('No se pudo abrir la impresión. La orden no cambió.');
    expect(panel().textContent).toContain('P-0001');
    m.ctl.expectNone((r) => r.method !== 'GET');
  });
});

describe('Órdenes de compra: hoja carta (IT-1248, AC-6)', () => {
  const CARTA = '@page{size:letter;margin:12mm}';

  it('sin cat.costo.consultar la hoja carta no trae costos ni importes', () => {
    const html = htmlDeOrden({
      ...ENVIADA,
      importeTotal: undefined,
      lineas: [{ ...LINEA, costoUnitario: undefined, importe: undefined }],
    } as unknown as Orden);
    expect(html).toContain(CARTA);
    expect(html).toContain('COD-001');
    expect(html).not.toContain('Costo unitario');
    expect(html).not.toContain('Importe');
    expect(html).not.toContain('Total sin impuestos');
    expect(html).not.toContain('1,000');
  });

  it('el texto de la orden va escapado en la hoja carta', () => {
    const html = htmlDeOrden({
      ...ENVIADA,
      observaciones: '<b>urgente</b>',
    } as unknown as Orden);
    expect(html).toContain('&lt;b&gt;urgente&lt;/b&gt;');
    expect(html).not.toContain('<b>urgente</b>');
  });
});
