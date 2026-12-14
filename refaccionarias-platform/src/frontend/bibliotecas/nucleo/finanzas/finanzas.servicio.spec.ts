import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { FinanzasServicio } from './finanzas.servicio';

const BASE = '/api/v1/fin';
const POS = '/api/v1/pos';
const K = 'clave-1';

/** El contrato exacto de SPEC-FIN-001 §5.1 (literales propios), con el servidor simulado. */
describe('FinanzasServicio: rutas y cuerpos de SPEC-FIN-001 §5.1 (IT-038)', () => {
  let api: FinanzasServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(FinanzasServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('crédito: GET por tercero; sin línea (404 fin.credito.sin_linea) es «sin crédito», no un error', async () => {
    const p = api.obtenerCredito('t-1');
    ctl
      .expectOne(`${BASE}/creditos/t-1`)
      .flush(
        { codigo: 'fin.credito.sin_linea', mensaje: 'x' },
        { status: 404, statusText: 'Not Found' },
      );
    const r = await p;
    expect(r.ok && r.valor).toBe(null);
  });

  it('crédito: otro 404 sí es un error', async () => {
    const p = api.obtenerCredito('t-1');
    ctl
      .expectOne(`${BASE}/creditos/t-1`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'Not Found' });
    expect((await p).ok).toBe(false);
  });

  it('crédito: PUT con limite, diasPlazo, estado, motivo y version; con Idempotency-Key', () => {
    void api.guardarCredito(
      't-1',
      { limite: 1000, diasPlazo: 15, estado: 'cancelada', motivo: 'm', version: 2 },
      K,
    );
    const q = ctl.expectOne(`${BASE}/creditos/t-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({
      limite: 1000,
      diasPlazo: 15,
      estado: 'cancelada',
      motivo: 'm',
      version: 2,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
  });

  it('por cobrar y estado de cuenta: filtros y rutas', () => {
    void api.listarPorCobrar({
      pagina: 1,
      tamano: 50,
      terceroId: 't-1',
      estado: 'abierto',
      vencidos: true,
    });
    const l = ctl.expectOne((r) => r.url === `${BASE}/por-cobrar`);
    expect(l.request.params.get('terceroId')).toBe('t-1');
    expect(l.request.params.get('estado')).toBe('abierto');
    expect(l.request.params.get('vencidos')).toBe('true');
    l.flush({});
    void api.obtenerDocumentoPorCobrar('d-1');
    ctl.expectOne(`${BASE}/por-cobrar/d-1`).flush({});
    void api.estadoDeCuenta('t-1', { desde: '2026-11-01', hasta: '2026-12-01' });
    const e = ctl.expectOne((r) => r.url === `${BASE}/por-cobrar/estado-cuenta/t-1`);
    expect(e.request.params.get('desde')).toBe('2026-11-01');
    expect(e.request.params.get('hasta')).toBe('2026-12-01');
    e.flush({});
    void api.estadoDeCuenta('t-1');
    const sin = ctl.expectOne((r) => r.url === `${BASE}/por-cobrar/estado-cuenta/t-1`);
    expect(sin.request.params.keys()).toEqual([]);
    sin.flush({});
  });

  it('el abono NO va a /fin/abonos: se cobra por POST /pos/cobros con documentoTipo fin.abono', () => {
    const cuerpo = {
      documentoTipo: 'fin.abono' as const,
      documentoId: 'ab-uuid',
      pagos: [{ pagoId: 'pg-uuid', formaPagoId: 'efectivo', importe: 600 }],
      abono: {
        terceroId: 't-1',
        aplicaciones: [{ documentoPorCobrarId: 'd-2', importe: 300 }],
        excedente: 'saldoFavor' as const,
      },
    };
    void api.cobrarAbono(cuerpo, K);
    const q = ctl.expectOne(`${POS}/cobros`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual(cuerpo);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
    ctl.expectNone(`${BASE}/abonos`);
  });

  it('consulta de un abono y lista de abonos', () => {
    void api.obtenerAbono('ab-1');
    ctl.expectOne(`${BASE}/abonos/ab-1`).flush({});
    void api.listarAbonos({ pagina: 1, tamano: 50, terceroId: 't-1', folio: 'AB-1' });
    const q = ctl.expectOne((r) => r.url === `${BASE}/abonos`);
    expect(q.request.params.get('terceroId')).toBe('t-1');
    expect(q.request.params.get('folio')).toBe('AB-1');
    q.flush({});
  });

  it('reversa de un abono: pagos reembolsables y POST /pos/reembolsos con tipo abono', () => {
    void api.pagosReembolsablesDeAbono('ab-1');
    const g = ctl.expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`);
    expect(g.request.params.get('documentoTipo')).toBe('fin.abono');
    expect(g.request.params.get('documentoId')).toBe('ab-1');
    g.flush({});
    const cuerpo = {
      tipo: 'abono' as const,
      abonoId: 'ab-1',
      operacionId: 'rv-uuid',
      motivoId: 'mo-1',
      reembolsos: [
        { pagoId: 'nuevo', compensaAPagoId: 'pg-1', formaPagoId: 'efectivo', importe: 600 },
      ],
      version: 4,
    };
    void api.revertirAbono(cuerpo, K);
    const q = ctl.expectOne(`${POS}/reembolsos`);
    expect(q.request.body).toEqual(cuerpo);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
  });

  it('DEC-228 (H-45): la reversa rechazada por una devolución a saldo a favor lo explica en español', async () => {
    const p = api.revertirAbono(
      {
        tipo: 'abono',
        abonoId: 'ab-1',
        operacionId: 'rv-1',
        motivoId: 'mo-1',
        reembolsos: [],
        version: 4,
      },
      K,
    );
    ctl
      .expectOne(`${POS}/reembolsos`)
      .flush({ codigo: 'fin.abono.devuelto_a_saldo_favor' }, { status: 422, statusText: 'x' });
    const r = await p;
    expect(!r.ok && r.error.mensaje).toBe(
      'No se puede revertir este abono: una devolución ya pasó a saldo a favor dinero abonado a uno de sus documentos. Mientras sea así, no se revierte ningún abono de ese documento.',
    );
  });

  it('saldos a favor: terceroId y conSaldo', () => {
    void api.listarSaldosFavor({ pagina: 1, tamano: 50, terceroId: 't-1', conSaldo: true });
    const q = ctl.expectOne((r) => r.url === `${BASE}/saldos-favor`);
    expect(q.request.params.get('terceroId')).toBe('t-1');
    expect(q.request.params.get('conSaldo')).toBe('true');
    q.flush({});
  });

  it('saldos a favor de proveedor (IT-631): lista, detalle, aplicar y revertir con sus cuerpos exactos', async () => {
    void api.listarSaldosFavorProveedor({
      pagina: 2,
      tamano: 25,
      proveedorId: 'pv-3',
      conSaldo: true,
    });
    const l = ctl.expectOne((r) => r.url === `${BASE}/saldos-favor-proveedor`);
    expect(l.request.params.get('proveedorId')).toBe('pv-3');
    expect(l.request.params.get('conSaldo')).toBe('true');
    expect(l.request.params.get('pagina')).toBe('2');
    l.flush({});
    void api.obtenerSaldoFavorProveedor('sf-3');
    ctl.expectOne(`${BASE}/saldos-favor-proveedor/sf-3`).flush({});
    void api.aplicarSaldoFavorProveedor(
      { operacionId: 'op-3', saldoFavorId: 'sf-3', documentoPorPagarId: 'dp-3', importe: 12.34 },
      K,
    );
    const a = ctl.expectOne(`${BASE}/saldos-favor-proveedor/aplicar`);
    expect(a.request.method).toBe('POST');
    expect(a.request.body).toEqual({
      operacionId: 'op-3',
      saldoFavorId: 'sf-3',
      documentoPorPagarId: 'dp-3',
      importe: 12.34,
    });
    expect(a.request.headers.get('Idempotency-Key')).toBe(K);
    a.flush({});
    const p = api.revertirAplicacionDeSaldoFavorProveedor(
      'ap-3',
      { operacionId: 'op-4', motivoId: 'mo-4' },
      K,
    );
    const v = ctl.expectOne(`${BASE}/saldos-favor-proveedor/aplicaciones/ap-3/revertir`);
    expect(v.request.method).toBe('POST');
    expect(v.request.body).toEqual({ operacionId: 'op-4', motivoId: 'mo-4' });
    expect(v.request.headers.get('Idempotency-Key')).toBe(K);
    v.flush({ codigo: 'fin.saldo_favor_proveedor.ya_revertido' }, { status: 409, statusText: 'x' });
    const r = await p;
    expect(!r.ok && r.error.mensaje).toBe('Esa aplicación del saldo a favor ya estaba revertida.');
  });

  it('fin.por_pagar.excede_saldo se explica en español (IT-631)', async () => {
    const p = api.aplicarSaldoFavorProveedor(
      { operacionId: 'op-5', saldoFavorId: 'sf-5', documentoPorPagarId: 'dp-5', importe: 1 },
      K,
    );
    ctl
      .expectOne(`${BASE}/saldos-favor-proveedor/aplicar`)
      .flush(
        { codigo: 'fin.por_pagar.excede_saldo', saldo: 0.5 },
        { status: 422, statusText: 'x' },
      );
    const r = await p;
    expect(!r.ok && r.error.mensaje).toContain('ya debe menos');
  });

  it('no hay ninguna ruta de edición ni de borrado de abonos, documentos ni saldos', () => {
    const metodos = Object.getOwnPropertyNames(FinanzasServicio.prototype);
    expect(metodos.some((m) => /editar|borrar|eliminar|ajustarSaldo/i.test(m))).toBe(false);
  });

  it('DEC-214 (IT-285): el abono y su reversa llevan el plazo de caja (30 s); las lecturas de FIN, no', () => {
    void api.cobrarAbono(
      {
        documentoTipo: 'fin.abono',
        documentoId: 'ab-9',
        pagos: [{ pagoId: 'pg-9', formaPagoId: 'efectivo', importe: 12.34 }],
        abono: { terceroId: 't-9' },
      },
      K,
    );
    const cobro = ctl.expectOne(`${POS}/cobros`);
    expect(cobro.request.timeout).toBe(30_000);
    cobro.flush({});
    void api.revertirAbono(
      {
        tipo: 'abono',
        abonoId: 'ab-9',
        operacionId: 'rv-9',
        motivoId: 'mo-9',
        reembolsos: [],
        version: 3,
      },
      K,
    );
    const reversa = ctl.expectOne(`${POS}/reembolsos`);
    expect(reversa.request.timeout).toBe(30_000);
    reversa.flush({});
    void api.obtenerAbono('ab-9');
    const lectura = ctl.expectOne(`${BASE}/abonos/ab-9`);
    expect(lectura.request.timeout).toBeUndefined();
    lectura.flush({});
    void api.guardarCredito('t-9', { limite: 10, diasPlazo: 5, version: 1 }, K);
    const credito = ctl.expectOne(`${BASE}/creditos/t-9`);
    expect(credito.request.timeout).toBeUndefined();
    credito.flush({});
  });
});

describe('IT-636: estado de cuenta del proveedor (SPEC-FIN-002 §5.2, AC-V1B-17)', () => {
  let api: FinanzasServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(FinanzasServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('GET /fin/por-pagar/estado-cuenta/{proveedorId} con los instantes tal cual; sin periodo, sin parámetros', async () => {
    const p = api.estadoDeCuentaProveedor('pv-7', {
      desde: '2026-10-01T06:00:00.000Z',
      hasta: '2026-11-01T06:00:00.000Z',
    });
    const e = ctl.expectOne((r) => r.url === `${BASE}/por-pagar/estado-cuenta/pv-7`);
    expect(e.request.method).toBe('GET');
    expect(e.request.params.get('desde')).toBe('2026-10-01T06:00:00.000Z');
    expect(e.request.params.get('hasta')).toBe('2026-11-01T06:00:00.000Z');
    expect(e.request.timeout).toBeUndefined();
    e.flush({ saldoFinal: 12.5 });
    expect(await p).toEqual({ ok: true, valor: { saldoFinal: 12.5 } });
    void api.estadoDeCuentaProveedor('pv/8');
    const sin = ctl.expectOne((r) => r.url === `${BASE}/por-pagar/estado-cuenta/pv%2F8`);
    expect(sin.request.params.keys()).toEqual([]);
    sin.flush({});
  });
});
