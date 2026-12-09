import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import { esUuidV7 } from '@nucleo/comun/identificadores';
import { SuperposicionServicio } from '@ui';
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
import { configurarInv, elegirOpcion, solicitud428 } from '../../pruebas/inv';
import { ANA, pagina, permisos } from '../../pruebas/ter-cat';
import { DocumentosProveedor } from './documentos-proveedor';

// Datos inventados: ningún dato del negocio ni del cliente.
const URL = `${API}/com/documentos-proveedor`;
const LISTA = `${URL}?pagina=1&tamano=50`;
const MOTIVOS = `${API}/core/catalogos/motivos`;
const DOC = {
  id: 'dp-1',
  tipo: 'factura',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  folioProveedor: 'F-100',
  fechaDocumento: '2026-12-01',
  vence: '2026-12-31',
  subtotal: 1000,
  impuestos: 160,
  total: 1160,
  importeReferencia: 1000,
  diferencia: 0,
  moneda: 'MXN',
  origenes: [{ tipo: 'com.recepcion', id: 're-1', importeReferencia: 1000 }],
  observaciones: null,
  autorizacionId: null,
  porPagarId: 'pp-1',
  estado: 'vigente',
  motivo: null,
  version: 3,
  creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
};
const SIN_COSTO_DOC = {
  ...DOC,
  importeReferencia: undefined,
  diferencia: undefined,
  origenes: [{ tipo: 'com.recepcion', id: 're-1' }],
};
const RECEPCION = {
  id: 're-1',
  folio: 'R-0001',
  compraId: 'cp-1',
  compraFolio: 'C-0001',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  importeRecibido: 1000,
  creadoEn: '2026-12-01T09:00:00-06:00',
};
const DEVOLUCION = {
  id: 'dv-1',
  folio: 'D-0001',
  recepcionId: 're-1',
  recepcionFolio: 'R-0001',
  compraId: 'cp-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  lineas: [],
  importeAFavor: 200,
  creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T09:00:00-06:00',
};
const MOTIVO = {
  id: 'mo-9',
  clave: 'M9',
  descripcion: 'Motivo de prueba nueve',
  activo: true,
  tipo: 'cancelacionDocumentoProveedor',
  version: 1,
};
const PROVEEDOR = { ...ANA, id: 'pv-1', nombre: 'Proveedor de prueba', roles: ['proveedor'] };
const REGISTRAR = ['com.documento_proveedor.registrar', 'ter.tercero.consultar'];
const TODOS = [...REGISTRAR, 'cat.costo.consultar'];
const SOLO_CXP = ['fin.cxp.administrar'];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const pulsar = (el: Element | null) => (el as HTMLButtonElement).click();
const esRecepciones = (r: { url: string; params: { get(k: string): string | null } }) =>
  r.url === `${API}/com/recepciones` &&
  r.params.get('proveedorId') === 'pv-1' &&
  r.params.get('sinDocumento') === 'true';

type Montaje = Awaited<ReturnType<typeof montar>>;

async function montar(p: string[] = TODOS, filas: object[] = [DOC], con428 = false) {
  const ctl = configurarInv(con428);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(DocumentosProveedor);
  f.detectChanges();
  if (p.includes('com.documento_proveedor.registrar') || p.includes('fin.cxp.administrar'))
    ctl.expectOne(LISTA).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
}

describe('Documentos del proveedor: lista (IT-470; SPEC-COM-002 §5.4, US-COM-017)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista folio, tipo, proveedor, total y estado; pasa axe', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('F-100');
    expect(t).toContain('Factura');
    expect(t).toContain('Proveedor de prueba');
    expect(t).toContain('$1,160.00');
    expect(t).toContain('Vigente');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('con solo fin.cxp.administrar se ve la lista pero no se ofrece registrar', async () => {
    const m = await montar(SOLO_CXP);
    expect(m.el.textContent).toContain('F-100');
    expect(boton(m.el, 'Registrar documento')).toBeNull();
  });

  it('sin ningún permiso no pide nada y lo dice', async () => {
    const m = await montar(['cat.costo.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para ver los documentos del proveedor');
    m.ctl.expectNone((r) => r.url.startsWith(URL));
  });

  it('error de la lista: se dice como error, no como vacío', async () => {
    const ctl = configurarInv();
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(DocumentosProveedor);
    f.detectChanges();
    ctl.expectOne(LISTA).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-error]')).not.toBeNull();
    expect(f.nativeElement.textContent).not.toContain('No hay documentos');
  });

  it('filtra por tipo y estado con los valores del servidor', async () => {
    const m = await montar();
    await elegirOpcion(m.esperar, m.el, 'Tipo', 'Nota de crédito');
    m.ctl.expectOne(`${LISTA}&tipo=notaCredito`).flush(pagina([]));
    await m.esperar();
    await elegirOpcion(m.esperar, m.el, 'Estado', 'Cancelado');
    m.ctl.expectOne(`${LISTA}&tipo=notaCredito&estado=cancelado`).flush(pagina([]));
    await m.esperar();
    expect(m.el.textContent).toContain('No hay documentos con ese filtro');
  });
});

describe('Documentos del proveedor: alta (IT-470; AC-V1B-09, AC-V1B-10, RP-COM-04, RP-COM-05)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrirAlta(m: Montaje) {
    boton(m.el, 'Registrar documento')?.click();
    await m.esperar();
  }

  /** Elige el proveedor y responde la lista de lo que aún no tiene documento. */
  async function elegirProveedor(m: Montaje, origenes: object[] = [RECEPCION], tipo = 'factura') {
    escribir(panel().querySelector('app-selector-tercero ui-busqueda input'), 'Prov');
    await esperarMs(400);
    await m.esperar();
    m.ctl
      .expectOne((r) => r.url === `${API}/ter/terceros` && r.params.get('q') === 'Prov')
      .flush(pagina([PROVEEDOR], 20));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Proveedor', 'Proveedor de prueba');
    if (tipo === 'factura') m.ctl.expectOne(esRecepciones).flush(pagina(origenes));
    else
      m.ctl
        .expectOne(
          (r) => r.url === `${API}/com/devoluciones` && r.params.get('proveedorId') === 'pv-1',
        )
        .flush(pagina(origenes));
    await m.esperar();
  }

  async function capturar(m: Montaje, subtotal = '1000', impuestos = '160') {
    escribir(campoPorEtiqueta(panel(), 'Folio del proveedor'), 'F-100');
    escribir(campoPorEtiqueta(panel(), 'Fecha del documento'), '2026-12-01');
    const vence = campoPorEtiqueta(panel(), 'Vence');
    if (vence) escribir(vence, '2026-12-31');
    escribir(campoPorEtiqueta(panel(), 'Subtotal'), subtotal);
    escribir(campoPorEtiqueta(panel(), 'Impuestos'), impuestos);
    await m.esperar();
  }

  const marcar = async (m: Montaje) => {
    pulsar(panel().querySelector('[data-origen]'));
    await m.esperar();
  };

  it('sin com.documento_proveedor.registrar no se ofrece el alta', async () => {
    const m = await montar(SOLO_CXP);
    expect(boton(m.el, 'Registrar documento')).toBeNull();
  });

  it('AC-V1B-09: cuerpo exacto de la factura con Idempotency-Key; total 1,160.00; se relee la lista; axe', async () => {
    const m = await montar();
    await abrirAlta(m);
    expect(await violacionesAxe(panel())).toEqual([]);
    await elegirProveedor(m);
    await capturar(m);
    await marcar(m);
    expect(panel().querySelector('[data-total]')?.textContent).toContain('$1,160.00');
    expect(panel().querySelector('[data-referencia]')?.textContent).toContain('$1,000.00');
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    const b = q.request.body as { documentoId: string };
    expect(b).toEqual({
      documentoId: expect.any(String),
      tipo: 'factura',
      proveedorId: 'pv-1',
      folioProveedor: 'F-100',
      fechaDocumento: '2026-12-01',
      vence: '2026-12-31',
      subtotal: 1000,
      impuestos: 160,
      origenes: [{ tipo: 'com.recepcion', id: 're-1' }],
    });
    expect(esUuidV7(b.documentoId)).toBe(true);
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(DOC);
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([DOC]));
  });

  it('suma exacta: 0.1 de subtotal y 0.2 de impuestos dan $0.30, sin error de coma flotante', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await capturar(m, '0.1', '0.2');
    expect(panel().querySelector('[data-total]')?.textContent).toContain('$0.30');
  });

  it('sin diferencia que mostrar sin antes ligar: pide proveedor, folio, fechas, importes y origen y no envía', async () => {
    const m = await montar();
    await abrirAlta(m);
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const t = panel().textContent ?? '';
    for (const x of [
      'Elige el proveedor',
      'Escribe el folio',
      'Escribe la fecha',
      'Escribe el vencimiento',
      'Escribe el subtotal',
      'Escribe los impuestos',
      'Elige al menos una recepción',
    ])
      expect(t).toContain(x);
    m.ctl.expectNone(URL);
  });

  it('la coma y los tres decimales se rechazan en subtotal e impuestos', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await capturar(m, '1,5', '0.123');
    await marcar(m);
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    expect(panel().textContent).toContain('punto decimal');
    m.ctl.expectNone(URL);
  });

  it('AC-V1B-10: la diferencia fuera de tolerancia llega como 428 y el reenvío lleva autorizacionId y la misma clave', async () => {
    const m = await montar(TODOS, [DOC], true);
    await abrirAlta(m);
    await elegirProveedor(m);
    await capturar(m, '1010', '0');
    await marcar(m);
    expect(panel().querySelector('[data-diferencia]')?.textContent).toContain('$10.00');
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    // Con `motivoRequerido: true` el diálogo pide el motivo antes de autorizar (atender428 no lo escribe).
    const primera = m.ctl.expectOne(URL);
    const clave = primera.request.headers.get('Idempotency-Key');
    const cuerpoOriginal = primera.request.body;
    primera.flush(
      {
        ...solicitud428('com.documento_proveedor.autorizar_diferencia', 10, 'importe'),
        motivoRequerido: true,
      },
      { status: 428, statusText: 'Precondition Required' },
    );
    for (let i = 0; i < 100 && !document.querySelector('.ui-dialogo'); i++) await esperarMs(5);
    await esperarMs(30);
    const d = document.querySelector('.ui-dialogo') as HTMLElement;
    escribir(campoPorEtiqueta(d, 'Acceso del autorizador'), 'jefe');
    escribir(campoPorEtiqueta(d, 'Contraseña del autorizador'), 'contrasena-del-jefe');
    escribir(campoPorEtiqueta(d, 'Motivo'), 'Diferencia de prueba');
    boton(d, 'Autorizar')?.click();
    await esperarMs(20);
    m.ctl
      .expectOne(`${API}/core/autorizaciones/sol-1/aprobar`)
      .flush({ id: 'sol-1', estado: 'aprobada' });
    await esperarMs(20);
    const reenvio = m.ctl.expectOne(URL);
    expect((cuerpoOriginal as { subtotal: number }).subtotal).toBe(1010);
    expect(reenvio.request.headers.get('Idempotency-Key')).toBe(clave);
    expect((reenvio.request.body as { autorizacionId: string }).autorizacionId).toBe('sol-1');
    reenvio.flush({ ...DOC, subtotal: 1010, autorizacionId: 'sol-1' });
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([DOC]));
  });

  it('RP-COM-04: origen ya documentado se explica y ofrece abrir el documento existente', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await capturar(m);
    await marcar(m);
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    m.ctl
      .expectOne(URL)
      .flush(
        { codigo: 'com.documento_proveedor.origen_ya_documentado', documentoId: 'dp-9' },
        { status: 422, statusText: 'x' },
      );
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'ya tiene un documento vigente',
    );
    pulsar(panel().querySelector('[data-abrir-existente]'));
    await m.esperar();
    m.ctl.expectOne(`${URL}/dp-9`).flush({ ...DOC, id: 'dp-9' });
    await m.esperar();
    expect(document.body.textContent).toContain('Documento existente');
  });

  it('el folio repetido se explica en su lugar', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await capturar(m);
    await marcar(m);
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    m.ctl
      .expectOne(URL)
      .flush({ codigo: 'com.documento_proveedor.repetido' }, { status: 422, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'con ese tipo y ese folio',
    );
  });

  it('un 409 ya_registrada es éxito: se lee por su identificador', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await capturar(m);
    await marcar(m);
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    const id = (q.request.body as { documentoId: string }).documentoId;
    q.flush({ codigo: 'com.documento_proveedor.ya_registrada' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${URL}/${id}`).flush(DOC);
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([DOC]));
  });

  it('respuesta perdida: el reintento usa la misma clave y el mismo cuerpo y no se edita nada antes', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await capturar(m);
    await marcar(m);
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const a = m.ctl.expectOne(URL);
    const clave = a.request.headers.get('Idempotency-Key');
    const cuerpo = a.request.body;
    a.flush({ codigo: 'x' }, { status: 503, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect((campoPorEtiqueta(panel(), 'Subtotal') as HTMLInputElement).disabled).toBe(true);
    pulsar(panel().querySelector('[data-reintentar]'));
    await m.esperar();
    const b = m.ctl.expectOne(URL);
    expect(b.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(b.request.body).toEqual(cuerpo);
    b.flush(DOC);
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([DOC]));
  });

  it('nota de crédito: liga devoluciones, no manda vence y muestra lo devuelto', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirOpcion(m.esperar, panel(), 'Tipo de documento', 'Nota de crédito');
    expect(campoPorEtiqueta(panel(), 'Vence')).toBeNull();
    await elegirProveedor(m, [DEVOLUCION], 'notaCredito');
    await capturar(m, '200', '0');
    await marcar(m);
    expect(panel().querySelector('[data-referencia]')?.textContent).toContain('Importe devuelto');
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    const q = m.ctl.expectOne(URL);
    expect(q.request.body).toEqual({
      documentoId: expect.any(String),
      tipo: 'notaCredito',
      proveedorId: 'pv-1',
      folioProveedor: 'F-100',
      fechaDocumento: '2026-12-01',
      subtotal: 200,
      impuestos: 0,
      origenes: [{ tipo: 'com.devolucion', id: 'dv-1' }],
    });
    q.flush({ ...DOC, tipo: 'notaCredito' });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([DOC]));
  });

  it('sin cat.costo.consultar no se muestran importes de referencia ni diferencia, y se registra igual', async () => {
    const m = await montar(REGISTRAR);
    await abrirAlta(m);
    await elegirProveedor(m, [{ ...RECEPCION, importeRecibido: undefined }]);
    await capturar(m);
    await marcar(m);
    expect(panel().querySelector('[data-referencia]')).toBeNull();
    expect(panel().querySelector('[data-diferencia]')).toBeNull();
    expect(panel().textContent).not.toContain('Importe recibido');
    pulsar(panel().querySelector('[data-registrar]'));
    await m.esperar();
    m.ctl.expectOne(URL).flush(SIN_COSTO_DOC);
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([DOC]));
  });

  it('la tolerancia y los roles son pendiente de dato: se dice, sin inventar valor', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await capturar(m, '1010', '0');
    await marcar(m);
    expect(panel().querySelector('[data-aviso-tolerancia]')?.textContent).toContain(
      'pendiente de dato',
    );
  });

  it('teclado: Enter en un campo no envía el documento', async () => {
    const m = await montar();
    await abrirAlta(m);
    await elegirProveedor(m);
    await capturar(m);
    await marcar(m);
    const c = campoPorEtiqueta(panel(), 'Folio del proveedor') as HTMLInputElement;
    c.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }),
    );
    await m.esperar();
    m.ctl.expectNone(URL);
  });
});

describe('Documentos del proveedor: detalle y cancelación (IT-470; RP-COM-06)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrir(doc: object = DOC, p: string[] = TODOS): Promise<Montaje> {
    const m = await montar(p, [doc]);
    boton(m.el, 'Ver documento F-100')?.click();
    await m.esperar();
    m.ctl.expectOne(`${URL}/dp-1`).flush(doc);
    await m.esperar();
    return m;
  }

  async function conMotivo(m: Montaje) {
    m.ctl
      .expectOne(
        (r) => r.url === MOTIVOS && r.params.get('tipo') === 'cancelacionDocumentoProveedor',
      )
      .flush(pagina([MOTIVO], 200));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Motivo', 'Motivo de prueba nueve');
  }

  it('muestra datos, orígenes, diferencia y adeudo; pasa axe', async () => {
    await abrir();
    const t = panel().textContent ?? '';
    expect(t).toContain('F-100');
    expect(t).toContain('$1,160.00');
    expect(t).toContain('Diferencia');
    expect(t).toContain('Documento por pagar creado');
    expect(panel().querySelectorAll('[data-origen]').length).toBe(1);
    expect(await violacionesAxe(panel())).toEqual([]);
  });

  it('con FIN apagado (sin porPagarId) dice que no hay adeudo en el sistema', async () => {
    await abrir({ ...DOC, porPagarId: null });
    expect(panel().querySelector('[data-sin-adeudo]')?.textContent).toContain('Sin adeudo');
  });

  it('sin cat.costo.consultar no hay importes de referencia ni diferencia', async () => {
    await abrir(SIN_COSTO_DOC, REGISTRAR);
    expect(panel().querySelector('[data-referencia]')).toBeNull();
    expect(panel().querySelector('[data-diferencia]')).toBeNull();
    expect(panel().textContent).toContain('$1,160.00');
  });

  it('con solo fin.cxp.administrar se ve el documento pero no se ofrece cancelar', async () => {
    await abrir(DOC, SOLO_CXP);
    expect(boton(panel(), 'Cancelar el documento')).toBeNull();
  });

  it('un documento cancelado no ofrece cancelar y muestra su motivo', async () => {
    await abrir({ ...DOC, estado: 'cancelado', motivo: 'Motivo de prueba' });
    expect(boton(panel(), 'Cancelar el documento')).toBeNull();
    expect(panel().querySelector('[data-motivo]')?.textContent).toContain('Motivo de prueba');
  });

  it('cancelar manda motivoId y versión con Idempotency-Key y relee la lista', async () => {
    const m = await abrir();
    boton(panel(), 'Cancelar el documento')?.click();
    await m.esperar();
    await conMotivo(m);
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    const q = m.ctl.expectOne(`${URL}/dp-1/cancelar`);
    expect(q.request.body).toEqual({ motivoId: 'mo-9', version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...DOC, estado: 'cancelado', version: 4 });
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pagina([]));
  });

  it('sin motivos en el catálogo lo dice como pendiente de dato y no deja cancelar', async () => {
    const m = await abrir();
    boton(panel(), 'Cancelar el documento')?.click();
    await m.esperar();
    m.ctl.expectOne((r) => r.url === MOTIVOS).flush(pagina([], 200));
    await m.esperar();
    expect(panel().querySelector('[data-sin-motivos]')).not.toBeNull();
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    expect(panel().textContent).toContain('Elige el motivo');
    m.ctl.expectNone(`${URL}/dp-1/cancelar`);
  });

  it('RP-COM-06: con pagos se explica y el documento sigue vigente', async () => {
    const m = await abrir();
    boton(panel(), 'Cancelar el documento')?.click();
    await m.esperar();
    await conMotivo(m);
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    m.ctl
      .expectOne(`${URL}/dp-1/cancelar`)
      .flush({ codigo: 'com.documento_proveedor.con_pagos' }, { status: 422, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('pagos o aplicaciones');
    expect(panel().textContent).toContain('Vigente');
  });

  it('un 409 de versión relee el documento y no reenvía', async () => {
    const m = await abrir();
    boton(panel(), 'Cancelar el documento')?.click();
    await m.esperar();
    await conMotivo(m);
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    m.ctl
      .expectOne(`${URL}/dp-1/cancelar`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${URL}/dp-1`).flush({ ...DOC, version: 5 });
    await m.esperar();
    expect(panel().querySelector('[data-releido]')).not.toBeNull();
    m.ctl.expectNone(`${URL}/dp-1/cancelar`);
  });

  it('respuesta perdida de cancelar: el reintento usa la misma clave y el mismo cuerpo', async () => {
    const m = await abrir();
    boton(panel(), 'Cancelar el documento')?.click();
    await m.esperar();
    await conMotivo(m);
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    const a = m.ctl.expectOne(`${URL}/dp-1/cancelar`);
    const clave = a.request.headers.get('Idempotency-Key');
    a.flush({ codigo: 'x' }, { status: 503, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    pulsar(panel().querySelector('[data-confirmar]'));
    await m.esperar();
    const b = m.ctl.expectOne(`${URL}/dp-1/cancelar`);
    expect(b.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(b.request.body).toEqual({ motivoId: 'mo-9', version: 3 });
    b.flush({ ...DOC, estado: 'cancelado', version: 4 });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pagina([]));
  });

  it('cerrar la sesión con el panel abierto no deja avisos pendientes', async () => {
    const m = await abrir();
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });
});
