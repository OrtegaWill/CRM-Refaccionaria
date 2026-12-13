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
import { ANA, pagina, permisos } from '../../pruebas/ter-cat';
import { CotizacionComparacion } from './cotizacion-comparacion';
import { Cotizaciones } from './cotizaciones';

// Datos inventados: ningún dato del negocio ni del cliente.
const URL = `${API}/com/cotizaciones-proveedor`;
const LISTA = `${URL}?pagina=1&tamano=50`;
const REQUISICIONES = `${API}/com/requisiciones?pagina=1&tamano=50&pendientes=true`;
const COTIZACION = {
  id: 'ct-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  requisicionId: null,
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
      cantidad: 10,
      requisicionLineaId: null,
      costoUnitario: 100,
    },
  ],
  registro: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  version: 1,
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
      cantidad: 10,
      atendida: 0,
      pendiente: 10,
      fechaRequerida: null,
      nota: null,
    },
  ],
  solicitante: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
  version: 1,
};
const TODOS = [
  'com.compra.registrar',
  'cat.costo.consultar',
  'cat.producto.consultar',
  'ter.tercero.consultar',
];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));

describe('Cotizaciones de proveedor (IT-402; SPEC-COM-002 §5.2, FR-COM-007, US-COM-011)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p: string[] = TODOS, filas: object[] = [COTIZACION]) {
    const ctl = configurarInv();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(Cotizaciones);
    f.detectChanges();
    if (p.includes('com.compra.registrar') && p.includes('cat.costo.consultar'))
      ctl.expectOne(LISTA).flush(pagina(filas));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
  }

  async function elegirProveedor(m: Awaited<ReturnType<typeof montar>>) {
    escribir(panel().querySelector('app-selector-tercero ui-busqueda input'), 'Prov');
    await esperarMs(400);
    await m.esperar();
    m.ctl
      .expectOne((r) => r.url === `${API}/ter/terceros` && r.params.get('q') === 'Prov')
      .flush(pagina([PROVEEDOR], 20));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Proveedor', 'Proveedor de prueba');
  }

  async function abrirAlta(
    m: Awaited<ReturnType<typeof montar>>,
    zona: string | null = 'America/Mexico_City',
  ) {
    boton(m.el, 'Registrar cotización')?.click();
    await m.esperar();
    m.ctl.expectOne(REQUISICIONES).flush(pagina([]));
    await m.esperar();
    await responderZona(m, zona);
  }

  async function agregarLinea(m: Awaited<ReturnType<typeof montar>>, cant: string, costo: string) {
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

  const responderZona = async (
    m: Awaited<ReturnType<typeof montar>>,
    zonaHoraria: string | null,
  ) => {
    m.ctl.expectOne(`${API}/core/sesiones/contexto`).flush({
      empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
      sucursal: { id: 's-1', codigo: 'CEN', nombre: 'Centro', ...(zonaHoraria && { zonaHoraria }) },
    });
    await m.esperar();
  };

  // A las 10:30 UTC del 10 de marzo el aparato está en el 10; Kiritimati ya en el 11 y Pago Pago todavía en el 9.
  describe('BR-CORE-007: la fecha propuesta es el hoy de la sucursal (IT-565)', () => {
    beforeEach(() => {
      vi.useFakeTimers({ toFake: ['Date'] });
      vi.setSystemTime(new Date('2026-03-10T10:30:00Z'));
    });
    afterEach(() => vi.useRealTimers());

    it.each([
      ['Pacific/Kiritimati', '2026-03-11'],
      ['Pacific/Pago_Pago', '2026-03-09'],
      [null, ''],
    ])('zona %s: propone «%s»', async (zona, esperada) => {
      const m = await montar();
      await abrirAlta(m, zona);
      expect(campoPorEtiqueta(panel(), 'Fecha de la cotización')!.value).toBe(esperada);
    });
  });

  it('lista proveedor, vigencia, plazo y estado; pasa axe', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Proveedor de prueba');
    expect(t).toContain('2026-12-31');
    expect(t).toContain('5 días');
    expect(t).toContain('Vigente');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin cat.costo.consultar no pide nada, no ofrece el alta y lo dice', async () => {
    const m = await montar(['com.compra.registrar']);
    expect(m.el.textContent).toContain('No tienes permiso para ver cotizaciones de proveedor');
    expect(boton(m.el, 'Registrar cotización')).toBeNull();
    m.ctl.expectNone((r) => r.url.startsWith(URL));
  });

  it('error de la lista: se dice como error, no como vacío', async () => {
    const ctl = configurarInv();
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(Cotizaciones);
    f.detectChanges();
    ctl.expectOne(LISTA).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-error]')).not.toBeNull();
    expect(f.nativeElement.textContent).not.toContain('No hay cotizaciones');
  });

  it('la vista «solo vigentes» pide vigentes=true', async () => {
    const m = await montar();
    (
      Array.from(m.el.querySelectorAll('[role="radio"]')).find((r) =>
        r.textContent?.includes('Solo vigentes'),
      ) as HTMLElement
    ).click();
    await m.esperar();
    m.ctl.expectOne(`${LISTA}&vigentes=true`).flush(pagina([]));
  });

  it('valida proveedor, fecha y productos; no se envía incompleto', async () => {
    const m = await montar();
    await abrirAlta(m);
    escribir(campoPorEtiqueta(panel(), 'Fecha de la cotización'), '01/12/2026');
    escribir(campoPorEtiqueta(panel(), 'Plazo de entrega'), '2,5');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const t = panel().textContent ?? '';
    expect(t).toContain('Elige el proveedor');
    expect(t).toContain('AAAA-MM-DD');
    expect(t).toContain('número entero de días');
    expect(t).toContain('Agrega al menos un producto');
    m.ctl.expectNone(URL);
  });

  it('el costo con coma se rechaza y pide punto decimal', async () => {
    const m = await montar();
    await abrirAlta(m);
    escribir(campoPorEtiqueta(panel(), 'Costo unitario'), '1,5');
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '2');
    (panel().querySelector('[data-agregar-linea]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().textContent).toContain('punto decimal');
  });

  it('cuerpo exacto: identificadores propios, costo sin IVA, sin empresa ni sucursal y con Idempotency-Key', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    escribir(campoPorEtiqueta(panel(), 'Fecha de la cotización'), '2026-12-01');
    escribir(campoPorEtiqueta(panel(), 'Vigente hasta'), '2026-12-31');
    escribir(campoPorEtiqueta(panel(), 'Plazo de entrega'), '5');
    escribir(campoPorEtiqueta(panel(), 'Referencia del proveedor'), 'REF-1');
    await agregarLinea(m, '10', '0.1');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    const b = q.request.body as { cotizacionId: string; lineas: { lineaId: string }[] };
    expect(b).toEqual({
      cotizacionId: expect.any(String),
      proveedorId: 'pv-1',
      referenciaProveedor: 'REF-1',
      fecha: '2026-12-01',
      vigenteHasta: '2026-12-31',
      plazoEntregaDias: 5,
      lineas: [
        { lineaId: expect.any(String), conceptoId: 'c-1', cantidad: 10, costoUnitario: 0.1 },
      ],
    });
    expect(esUuidV7(b.cotizacionId) && esUuidV7(b.lineas[0].lineaId)).toBe(true);
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(COTIZACION);
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([COTIZACION]));
  });

  it('con requisición, la línea se toma de ella y viaja requisicionLineaId', async () => {
    const m = await montar();
    boton(m.el, 'Registrar cotización')?.click();
    await m.esperar();
    m.ctl.expectOne(REQUISICIONES).flush(pagina([REQ]));
    await m.esperar();
    await responderZona(m, 'America/Mexico_City');
    await elegirProveedor(m);
    await elegirOpcion(m.esperar, panel(), 'Requisición', 'Q-0001');
    m.ctl.expectOne(`${API}/com/requisiciones/rq-1`).flush(REQ);
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Línea de la requisición', 'COD-001');
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '10');
    escribir(campoPorEtiqueta(panel(), 'Costo unitario'), '95');
    (panel().querySelector('[data-agregar-linea]') as HTMLButtonElement).click();
    await m.esperar();
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    const b = q.request.body as { fecha: string };
    expect(b).toEqual({
      cotizacionId: expect.any(String),
      proveedorId: 'pv-1',
      requisicionId: 'rq-1',
      fecha: expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/),
      lineas: [
        {
          lineaId: expect.any(String),
          conceptoId: 'c-1',
          cantidad: 10,
          costoUnitario: 95,
          requisicionLineaId: 'rl-1',
        },
      ],
    });
    q.flush(COTIZACION);
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([]));
  });

  it('respuesta perdida: el reintento repite la misma clave y el mismo cuerpo', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await agregarLinea(m, '10', '100');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const a = m.ctl.expectOne(URL);
    const clave = a.request.headers.get('Idempotency-Key');
    a.flush({ codigo: 'x' }, { status: 503, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    (panel().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await m.esperar();
    const b = m.ctl.expectOne(URL);
    expect(b.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(b.request.body).toEqual(a.request.body);
    b.flush(COTIZACION);
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([COTIZACION]));
  });

  it('409 ya registrada es un éxito: se lee por su identificador y se cierra el panel', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await agregarLinea(m, '10', '100');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    const id = (q.request.body as { cotizacionId: string }).cotizacionId;
    q.flush(
      { codigo: 'com.cotizacion_proveedor.ya_registrada', id },
      { status: 409, statusText: 'x' },
    );
    await m.esperar();
    m.ctl.expectOne(`${URL}/${id}`).flush(COTIZACION);
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([COTIZACION]));
  });

  it('cerrar con el envío en vuelo pide confirmación y, si se cierra, la lista se relee con la respuesta tardía', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await agregarLinea(m, '10', '100');
    (panel().querySelector('[data-registrar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    (panel().querySelector('[data-cancelar]') as HTMLButtonElement).click();
    await m.esperar();
    expect(document.body.textContent).toContain('Cotización sin confirmar');
    expect(document.body.textContent).toContain('pudo quedar registrada');
    boton(document.body, 'Cerrar sin confirmar')?.click();
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([]));
    q.flush(COTIZACION);
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([COTIZACION]));
  });

  it('descartar: cuerpo con la versión y clave; no se edita; una descartada no ofrece descartar', async () => {
    const m = await montar();
    boton(m.el, 'Ver cotización de Proveedor de prueba')?.click();
    await m.esperar();
    m.ctl.expectOne(`${URL}/ct-1`).flush(COTIZACION);
    await m.esperar();
    expect(panel().textContent).toContain('$100.0000');
    expect(boton(panel(), 'Editar')).toBeNull();
    boton(panel(), 'Descartar cotización')?.click();
    await m.esperar();
    const q = m.ctl.expectOne(`${URL}/ct-1/descartar`);
    expect(q.request.body).toEqual({ version: 1 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...COTIZACION, descartada: true, version: 2 });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([]));
  });

  it('409 de versión al descartar: se vuelve a leer y no se reenvía solo', async () => {
    const m = await montar();
    boton(m.el, 'Ver cotización de Proveedor de prueba')?.click();
    await m.esperar();
    m.ctl.expectOne(`${URL}/ct-1`).flush(COTIZACION);
    await m.esperar();
    boton(panel(), 'Descartar cotización')?.click();
    await m.esperar();
    m.ctl
      .expectOne(`${URL}/ct-1/descartar`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${URL}/ct-1`).flush({ ...COTIZACION, descartada: true, version: 2 });
    await m.esperar();
    m.ctl.expectNone(`${URL}/ct-1/descartar`);
    expect(panel().textContent).toContain('Descartada');
    expect(boton(panel(), 'Descartar cotización')).toBeNull();
  });
});

describe('Comparación de cotizaciones (IT-402; SPEC-COM-002 §5.2, AC-V1B-03, DN-05)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });
  const P1 = { id: 'pv-1', nombre: 'Proveedor uno' };
  const P2 = { id: 'pv-2', nombre: 'Proveedor dos' };
  const P3 = { id: 'pv-3', nombre: 'Proveedor tres' };
  const renglon = (
    p: typeof P1,
    cot: string,
    costo: number,
    plazo: number | null,
    v: string,
    mc = false,
    mp = false,
  ) => ({
    conceptoId: 'c-1',
    codigo: 'COD-001',
    nombre: 'Concepto de prueba uno',
    proveedor: p,
    cotizacionId: cot,
    costoUnitario: costo,
    plazoEntregaDias: plazo,
    vigenteHasta: v,
    menorCosto: mc,
    menorPlazo: mp,
  });

  async function montar(p: string[] = TODOS) {
    const ctl = configurarInv();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(CotizacionComparacion);
    f.detectChanges();
    if (p.includes('com.compra.registrar') && p.includes('cat.costo.consultar'))
      ctl.expectOne(REQUISICIONES).flush(pagina([REQ]));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
  }

  it('AC-V1B-03: marca menor costo y menor plazo con texto, la vencida va aparte y sin marca, y no hay forma de elegir', async () => {
    const m = await montar();
    await elegirOpcion(m.esperar, m.el, 'Requisición', 'Q-0001');
    boton(m.el, 'Comparar')?.click();
    await m.esperar();
    const q = m.ctl.expectOne(`${URL}/comparacion?requisicionId=rq-1`);
    q.flush({
      renglones: [
        renglon(P1, 'ct-1', 100, 5, '2026-12-31', false, true),
        renglon(P2, 'ct-2', 95, 9, '2026-12-31', true, false),
      ],
      vencidas: [renglon(P3, 'ct-3', 90, 3, '2026-11-01')],
    });
    await m.esperar();
    const filas = Array.from(m.el.querySelectorAll('[data-renglon]')).map(
      (r) => r.textContent ?? '',
    );
    expect(filas).toHaveLength(2);
    expect(filas[0]).toContain('Proveedor uno');
    expect(filas[0]).toContain('Menor plazo');
    expect(filas[0]).not.toContain('Menor costo');
    expect(filas[1]).toContain('Menor costo');
    expect(filas[1]).not.toContain('Menor plazo');
    const venc = Array.from(m.el.querySelectorAll('[data-vencida]')).map(
      (r) => r.textContent ?? '',
    );
    expect(venc).toHaveLength(1);
    expect(venc[0]).toContain('Proveedor tres');
    expect(venc[0]).not.toContain('Menor');
    expect(m.el.textContent).toContain('no elige proveedor ni crea órdenes');
    expect(boton(m.el, 'Elegir')).toBeNull();
    expect(boton(m.el, 'Crear orden')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('por producto pide conceptoId; sin elegir nada no consulta y lo dice', async () => {
    const m = await montar();
    boton(m.el, 'Comparar')?.click();
    await m.esperar();
    expect(m.el.querySelector('[data-falta]')).not.toBeNull();
    m.ctl.expectNone((r) => r.url.startsWith(`${URL}/comparacion`));
    (
      Array.from(m.el.querySelectorAll('[role="radio"]')).find((r) =>
        r.textContent?.includes('Por producto'),
      ) as HTMLElement
    ).click();
    await m.esperar();
    expect(m.el.querySelector('app-selector-concepto')).not.toBeNull();
    expect(m.el.querySelector('app-selector-requisicion')).toBeNull();
  });

  it('empate de menor costo: todos los empatados se marcan; un plazo vacío se dice «Sin plazo»', async () => {
    const m = await montar();
    await elegirOpcion(m.esperar, m.el, 'Requisición', 'Q-0001');
    boton(m.el, 'Comparar')?.click();
    await m.esperar();
    m.ctl.expectOne(`${URL}/comparacion?requisicionId=rq-1`).flush({
      renglones: [
        renglon(P1, 'ct-1', 100, null, '2026-12-31', true, false),
        renglon(P2, 'ct-2', 100, 4, '2026-12-31', true, true),
      ],
      vencidas: [],
    });
    await m.esperar();
    const filas = Array.from(m.el.querySelectorAll('[data-renglon]')).map(
      (r) => r.textContent ?? '',
    );
    expect(filas.every((f) => f.includes('Menor costo'))).toBe(true);
    expect(filas[0]).toContain('Sin plazo');
  });

  it('sin cotizaciones lo dice; un error se dice como error', async () => {
    const m = await montar();
    await elegirOpcion(m.esperar, m.el, 'Requisición', 'Q-0001');
    boton(m.el, 'Comparar')?.click();
    await m.esperar();
    m.ctl.expectOne(`${URL}/comparacion?requisicionId=rq-1`).flush({ renglones: [], vencidas: [] });
    await m.esperar();
    expect(m.el.textContent).toContain('No hay cotizaciones para comparar');
    boton(m.el, 'Comparar')?.click();
    await m.esperar();
    m.ctl
      .expectOne(`${URL}/comparacion?requisicionId=rq-1`)
      .flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await m.esperar();
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.textContent).not.toContain('No hay cotizaciones para comparar');
  });

  it('sin cat.costo.consultar no pide nada y lo dice', async () => {
    const m = await montar(['com.compra.registrar']);
    expect(m.el.querySelector('[data-sin-permiso]')).not.toBeNull();
    m.ctl.expectNone((r) => r.url.startsWith(URL));
  });
});
