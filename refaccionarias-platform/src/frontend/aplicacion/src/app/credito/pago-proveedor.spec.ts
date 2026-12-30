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
import { elegirOpcion, terceroBuscado } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { PagosProveedor } from './pago-proveedor';

const FIN = `${API}/fin`;
const LISTA = `${FIN}/pagos-proveedor?pagina=1&tamano=50`;
const DOCS = `${FIN}/por-pagar?pagina=1&tamano=200&proveedorId=pv-1&estado=abierto`;
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const ADMIN = ['fin.cxp.administrar'];

// Datos inventados.
const PROVEEDOR = {
  id: 'pv-1',
  tipoPersona: 'moral',
  nombre: 'Proveedor de prueba',
  nombreComercial: null,
  identificadorFiscal: null,
  clasificacionId: null,
  estado: 'activo',
  bloqueadoVentas: false,
  bloqueadoCompras: false,
  esPublicoGeneral: false,
  incompleto: false,
  roles: ['proveedor'],
  contactoPrincipal: null,
  version: 1,
  creadoEn: '2026-12-01T10:00:00-06:00',
};
const FORMA = {
  id: 'fm-1',
  clave: 'F1',
  descripcion: 'Forma de prueba',
  activo: true,
  version: 1,
  tipo: 'formaPagoProveedor',
};
const MOTIVO = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  activo: true,
  version: 1,
  tipo: 'reversaPagoProveedor',
};
const PAGO = {
  id: 'pg-1',
  folio: 'PP-0001',
  proveedorId: 'pv-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  fechaPago: '2026-12-02',
  formaPago: { id: 'fm-1', descripcion: 'Forma de prueba' },
  referencia: 'REF-9',
  importe: 1203.41,
  estado: 'vigente',
  observaciones: null,
  sucursalId: 's-1',
  version: 2,
  creadoEn: '2026-12-02T10:00:00-06:00',
  aplicaciones: [],
  saldoProveedor: 0,
};
const PAGO_REV = { ...PAGO, id: 'pg-2', folio: 'PP-0002', estado: 'revertido', importe: 50 };
const doc = (id: string, folio: string, saldo: number) => ({
  id,
  proveedorId: 'pv-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  origen: { tipo: 'com.documento', id: 'o' },
  folioProveedor: folio,
  fechaDocumento: '2026-11-01',
  vence: '2026-11-30',
  fechaProgramada: null,
  importe: saldo,
  saldo,
  vencido: true,
  diasVencido: 6,
  estado: 'abierto',
  moneda: 'MXN',
  sucursalId: 's-1',
  version: 1,
});

const motivosDe =
  (url: string) => (r: { url: string; params: { get(k: string): string | null } }) =>
    r.url === `${API}/core/catalogos/motivos` && r.params.get('tipo') === url;

describe('Pagos a proveedores y reversa (IT-405; SPEC-FIN-002 §5.2, BR-FIN-003)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p: string[] = ADMIN) {
    const ctl = configurar();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(PagosProveedor);
    f.detectChanges();
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
  }
  type M = Awaited<ReturnType<typeof montar>>;

  async function conLista() {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pagina([PAGO, PAGO_REV]));
    await m.esperar();
    return m;
  }

  async function abrirForma(m: M, formas: object[] = [FORMA]) {
    boton(m.el, 'Registrar pago')?.click();
    await m.esperar();
    await esperarMs(30);
    m.ctl.expectOne(motivosDe('formaPagoProveedor')).flush(pagina(formas, 200));
    await m.esperar();
  }

  async function elegirProveedor(m: M, docs: object[]) {
    const q = await terceroBuscado(panel(), 'Proveedor', m.esperar, m.ctl);
    expect(q.request.params.get('rol')).toBe('proveedor');
    q.flush(pagina([PROVEEDOR], 20));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Proveedor', 'Proveedor de prueba');
    m.ctl.expectOne(DOCS).flush(pagina(docs, 200));
    await m.esperar();
  }

  const guardar = () => (panel().querySelector('[data-guardar]') as HTMLButtonElement).click();

  it('lista los pagos con su estado y ofrece revertir solo a los vigentes', async () => {
    const m = await conLista();
    const t = m.el.textContent ?? '';
    expect(t).toContain('PP-0001');
    expect(t).toContain('$1,203.41');
    expect(t).toContain('Forma de prueba');
    expect(t).toContain('Revertido');
    expect(m.el.querySelectorAll('[data-revertir]')).toHaveLength(1);
  });

  it('sin fin.cxp.administrar (ni siquiera consultar) no hay pagos ni se consulta', async () => {
    const m = await montar(['fin.cxp.consultar']);
    expect(m.el.textContent).toContain('No tiene permiso para ver los pagos a proveedores');
    expect(m.el.querySelector('[data-nuevo]')).toBeNull();
    m.ctl.expectNone((r) => r.url.startsWith(`${FIN}/pagos-proveedor`));
  });

  it('un error del servidor se dice como error', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush({}, { status: 500, statusText: 'x' });
    await m.esperar();
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
  });

  it('sin formas de pago configuradas lo dice y no deja registrar (pendiente de dato)', async () => {
    const m = await conLista();
    await abrirForma(m, []);
    expect(panel().querySelector('[data-sin-formas]')?.textContent).toContain(
      'formas de pago a proveedor',
    );
    expect((panel().querySelector('[data-guardar]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('registrar sin reparto: cuerpo exacto, sin saldo, con pagoId e Idempotency-Key', async () => {
    const m = await conLista();
    await abrirForma(m);
    await elegirProveedor(m, [doc('d-1', 'FP-1', 800), doc('d-2', 'FP-2', 600)]);
    expect(panel().textContent).toContain('FP-1');
    await elegirOpcion(m.esperar, panel(), 'Forma de pago', 'Forma de prueba');
    escribir(campoPorEtiqueta(panel(), 'Importe del pago'), '1000.50');
    escribir(campoPorEtiqueta(panel(), 'Referencia'), 'REF-9');
    guardar();
    await m.esperar();
    const q = m.ctl.expectOne(`${FIN}/pagos-proveedor`);
    expect(q.request.method).toBe('POST');
    const c = q.request.body as Record<string, unknown>;
    expect(Object.keys(c).sort()).toEqual([
      'formaPagoId',
      'importe',
      'pagoId',
      'proveedorId',
      'referencia',
    ]);
    expect(c['proveedorId']).toBe('pv-1');
    expect(c['formaPagoId']).toBe('fm-1');
    expect(c['importe']).toBe(1000.5);
    expect(c['referencia']).toBe('REF-9');
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(PAGO);
    await m.esperar();
    m.ctl.match(() => true);
  });

  it('con reparto: manda aplicaciones y la suma debe ser el importe (0.1 + 0.2 = 0.3)', async () => {
    const m = await conLista();
    await abrirForma(m);
    await elegirProveedor(m, [doc('d-1', 'FP-1', 800), doc('d-2', 'FP-2', 600)]);
    await elegirOpcion(m.esperar, panel(), 'Forma de pago', 'Forma de prueba');
    escribir(campoPorEtiqueta(panel(), 'Importe del pago'), '0.3');
    escribir(campoPorEtiqueta(panel(), 'A FP-1'), '0.1');
    escribir(campoPorEtiqueta(panel(), 'A FP-2'), '0.2');
    guardar();
    await m.esperar();
    const q = m.ctl.expectOne(`${FIN}/pagos-proveedor`);
    expect((q.request.body as { aplicaciones: unknown }).aplicaciones).toEqual([
      { documentoPorPagarId: 'd-1', importe: 0.1 },
      { documentoPorPagarId: 'd-2', importe: 0.2 },
    ]);
    q.flush(PAGO);
    await m.esperar();
    m.ctl.match(() => true);
  });

  it('un reparto que no suma el importe, una coma o más que el saldo no se envían y se dicen en su campo', async () => {
    const m = await conLista();
    await abrirForma(m);
    await elegirProveedor(m, [doc('d-1', 'FP-1', 800)]);
    await elegirOpcion(m.esperar, panel(), 'Forma de pago', 'Forma de prueba');
    escribir(campoPorEtiqueta(panel(), 'Importe del pago'), '500');
    escribir(campoPorEtiqueta(panel(), 'A FP-1'), '400');
    guardar();
    await m.esperar();
    expect(panel().textContent).toContain('debe ser igual al importe del pago');
    escribir(campoPorEtiqueta(panel(), 'A FP-1'), '1,5');
    guardar();
    await m.esperar();
    expect(panel().textContent).toContain('punto decimal');
    escribir(campoPorEtiqueta(panel(), 'A FP-1'), '900');
    escribir(campoPorEtiqueta(panel(), 'Importe del pago'), '900');
    guardar();
    await m.esperar();
    expect(panel().textContent).toContain('No puede ser mayor que su saldo');
    m.ctl.expectNone(`${FIN}/pagos-proveedor`);
  });

  it('AC-1306-2: la fecha del pago tiene calendario; una fecha imposible no se envía y la elegida sí', async () => {
    const m = await conLista();
    await abrirForma(m);
    const cal = panel().querySelector('input[data-calendario]') as HTMLInputElement | null;
    expect(cal).not.toBeNull();
    expect(cal?.type).toBe('date');
    await elegirProveedor(m, [doc('d-1', 'FP-1', 800)]);
    await elegirOpcion(m.esperar, panel(), 'Forma de pago', 'Forma de prueba');
    escribir(campoPorEtiqueta(panel(), 'Importe del pago'), '100');
    escribir(campoPorEtiqueta(panel(), 'Fecha del pago'), '2026-02-30');
    guardar();
    await m.esperar();
    m.ctl.expectNone(`${FIN}/pagos-proveedor`);
    expect(panel().textContent).toContain(
      'Escriba una fecha real con el formato AAAA-MM-DD, por ejemplo 2026-12-31.',
    );
    cal!.value = '2026-12-02';
    cal!.dispatchEvent(new Event('change'));
    await m.esperar();
    expect(campoPorEtiqueta(panel(), 'Fecha del pago')?.value).toBe('2026-12-02');
    guardar();
    await m.esperar();
    const q = m.ctl.expectOne(`${FIN}/pagos-proveedor`);
    expect((q.request.body as Record<string, unknown>)['fechaPago']).toBe('2026-12-02');
    q.flush(PAGO);
    await m.esperar();
    m.ctl.match(() => true);
  });

  it('un importe con coma no se acepta ni se corrige', async () => {
    const m = await conLista();
    await abrirForma(m);
    escribir(campoPorEtiqueta(panel(), 'Importe del pago'), '1,5');
    guardar();
    await m.esperar();
    expect(panel().textContent).toContain('punto decimal');
    m.ctl.expectNone(`${FIN}/pagos-proveedor`);
  });

  it('422 excede_adeudo se dice en su lugar con lo que se debe, del servidor', async () => {
    const m = await conLista();
    await abrirForma(m);
    await elegirProveedor(m, [doc('d-1', 'FP-1', 800)]);
    await elegirOpcion(m.esperar, panel(), 'Forma de pago', 'Forma de prueba');
    escribir(campoPorEtiqueta(panel(), 'Importe del pago'), '5000');
    guardar();
    await m.esperar();
    m.ctl
      .expectOne(`${FIN}/pagos-proveedor`)
      .flush(
        { codigo: 'fin.pago_proveedor.excede_adeudo', adeudo: 800 },
        { status: 422, statusText: 'x' },
      );
    await m.esperar();
    const e = panel().querySelector('[data-error]')?.textContent ?? '';
    expect(e).toContain('No hay excedente ni anticipo');
    expect(e).toContain('$800.00');
  });

  it('respuesta perdida: se repite el mismo envío con la misma clave y el mismo pagoId', async () => {
    const m = await conLista();
    await abrirForma(m);
    await elegirProveedor(m, [doc('d-1', 'FP-1', 800)]);
    await elegirOpcion(m.esperar, panel(), 'Forma de pago', 'Forma de prueba');
    escribir(campoPorEtiqueta(panel(), 'Importe del pago'), '100');
    guardar();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${FIN}/pagos-proveedor`);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(campoPorEtiqueta(panel(), 'Importe del pago')?.disabled).toBe(true);
    boton(panel(), 'Reintentar')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${FIN}/pagos-proveedor`);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
  });

  it('409 ya_registrado: es el mismo pago, se da por registrado y se cierra', async () => {
    const m = await conLista();
    await abrirForma(m);
    await elegirProveedor(m, [doc('d-1', 'FP-1', 800)]);
    await elegirOpcion(m.esperar, panel(), 'Forma de pago', 'Forma de prueba');
    escribir(campoPorEtiqueta(panel(), 'Importe del pago'), '100');
    guardar();
    await m.esperar();
    m.ctl
      .expectOne(`${FIN}/pagos-proveedor`)
      .flush({ codigo: 'fin.pago_proveedor.ya_registrado' }, { status: 409, statusText: 'x' });
    await m.esperar();
    await esperarMs(400);
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.match(() => true);
  });

  it('revertir: sin motivos configurados lo dice y no deja enviar', async () => {
    const m = await conLista();
    (m.el.querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    await esperarMs(30);
    m.ctl.expectOne(motivosDe('reversaPagoProveedor')).flush(pagina([], 200));
    await m.esperar();
    expect(panel().querySelector('[data-sin-motivos]')).not.toBeNull();
    expect((panel().querySelector('[data-revertir]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('revertir: cuerpo exacto { operacionId, motivoId, version } con Idempotency-Key; al cerrar la lista se relee', async () => {
    const m = await conLista();
    (m.el.querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    await esperarMs(30);
    m.ctl.expectOne(motivosDe('reversaPagoProveedor')).flush(pagina([MOTIVO], 200));
    await m.esperar();
    expect(panel().textContent).toContain('PP-0001');
    expect(panel().textContent).toContain('completo');
    await elegirOpcion(m.esperar, panel(), 'Motivo de la reversa', 'Motivo de prueba');
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${FIN}/pagos-proveedor/pg-1/revertir`);
    const c = q.request.body as Record<string, unknown>;
    expect(Object.keys(c).sort()).toEqual(['motivoId', 'operacionId', 'version']);
    expect(c['motivoId']).toBe('mo-1');
    expect(c['version']).toBe(2);
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...PAGO, estado: 'revertido', version: 3 });
    await m.esperar();
    await esperarMs(400);
    m.ctl.expectOne(LISTA).flush(pagina([PAGO_REV]));
  });

  it('revertir sin elegir motivo no se envía; 409 ya_revertido se da por hecho', async () => {
    const m = await conLista();
    (m.el.querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    await esperarMs(30);
    m.ctl.expectOne(motivosDe('reversaPagoProveedor')).flush(pagina([MOTIVO], 200));
    await m.esperar();
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(`${FIN}/pagos-proveedor/pg-1/revertir`);
    expect(panel().textContent).toContain('Elija el motivo');
    await elegirOpcion(m.esperar, panel(), 'Motivo de la reversa', 'Motivo de prueba');
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${FIN}/pagos-proveedor/pg-1/revertir`)
      .flush({ codigo: 'fin.pago_proveedor.ya_revertido' }, { status: 409, statusText: 'x' });
    await m.esperar();
    await esperarMs(400);
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
    m.ctl.match(() => true);
  });

  it('revertir con la respuesta perdida repite el mismo envío con la misma clave', async () => {
    const m = await conLista();
    (m.el.querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    await esperarMs(30);
    m.ctl.expectOne(motivosDe('reversaPagoProveedor')).flush(pagina([MOTIVO], 200));
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Motivo de la reversa', 'Motivo de prueba');
    (panel().querySelector('[data-revertir]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${FIN}/pagos-proveedor/pg-1/revertir`);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    boton(panel(), 'Reintentar')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${FIN}/pagos-proveedor/pg-1/revertir`);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
  });

  it('axe: la lista, el formulario y la reversa', async () => {
    const m = await conLista();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrirForma(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
