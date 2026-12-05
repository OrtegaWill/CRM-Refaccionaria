import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { CotizacionesServicio } from './cotizaciones.servicio';
import { DevolucionesServicio } from './devoluciones.servicio';

const API = '/api/v1';
const K = 'clave-1';

/** Rutas y cuerpos exactos de SPEC-VEN-002 §5.1, SPEC-VEN-003 §5.1 y SPEC-POS-001 §5.1 (literales propios; IT-042). */
describe('CotizacionesServicio: contrato de SPEC-VEN-002 §5.1 (IT-042)', () => {
  let api: CotizacionesServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: API, tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(CotizacionesServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('crear: POST /ven/cotizaciones con clave, ids de la terminal y totalEsperado; sin empresa ni sucursal', () => {
    const cuerpo = {
      cotizacionId: 'cot-1',
      clienteId: 'cl-1',
      lineas: [{ lineaId: 'l-1', conceptoId: 'c-1', cantidad: 2 }],
      totalEsperado: 232,
    };
    void api.crear(cuerpo, K);
    const q = ctl.expectOne(`${API}/ven/cotizaciones`);
    expect(q.request.method).toBe('POST');
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    expect(q.request.body).toEqual(cuerpo);
    expect(Object.keys(q.request.body)).not.toContain('empresaId');
    expect(Object.keys(q.request.body)).not.toContain('sucursalId');
    q.flush({});
  });

  it('editar: PUT con lineas completas, totalEsperado y version', () => {
    const cuerpo = {
      lineas: [{ lineaId: 'l-1', conceptoId: 'c-1', cantidad: 3 }],
      totalEsperado: 348,
      version: 4,
    };
    void api.editar('cot-1', cuerpo, K);
    const q = ctl.expectOne(`${API}/ven/cotizaciones/cot-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual(cuerpo);
    q.flush({});
  });

  it('convertir es una preparación sin efecto: sin Idempotency-Key', () => {
    void api.convertir('cot-1', { lineas: [{ cotizacionLineaId: 'cl-1', cantidad: 3 }] });
    const q = ctl.expectOne(`${API}/ven/cotizaciones/cot-1/convertir`);
    expect(q.request.method).toBe('POST');
    expect(q.request.headers.has('Idempotency-Key')).toBe(false);
    expect(q.request.body).toEqual({ lineas: [{ cotizacionLineaId: 'cl-1', cantidad: 3 }] });
    q.flush({});
  });

  it('perder: POST con motivoId, comentario y version, y clave', () => {
    void api.perder('cot-1', { motivoId: 'm-1', comentario: 'Se fue con otro', version: 2 }, K);
    const q = ctl.expectOne(`${API}/ven/cotizaciones/cot-1/perder`);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    expect(q.request.body).toEqual({ motivoId: 'm-1', comentario: 'Se fue con otro', version: 2 });
    q.flush({});
  });

  it('listar: filtros por nombre y solo los que traen valor', () => {
    void api.listar({ pagina: 1, tamano: 25, estado: 'abierta', porVencer: true });
    const q = ctl.expectOne((r) => r.url === `${API}/ven/cotizaciones`);
    expect(q.request.params.get('estado')).toBe('abierta');
    expect(q.request.params.get('porVencer')).toBe('true');
    expect(q.request.params.has('folio')).toBe(false);
    q.flush({ datos: [], pagina: 1, tamano: 25, total: 0 });
  });

  it('pdf: GET como PDF', () => {
    void api.pdf('cot-1');
    const q = ctl.expectOne(`${API}/ven/cotizaciones/cot-1/pdf`);
    expect(q.request.responseType).toBe('blob');
    expect(q.request.headers.get('Accept')).toBe('application/pdf');
    q.flush(new Blob());
  });

  it('motivos: solo los activos del tipo pedido', async () => {
    const p = api.listarMotivos('perdidaCotizacion');
    const q = ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`);
    expect(q.request.params.get('tipo')).toBe('perdidaCotizacion');
    q.flush({
      datos: [
        { id: 'm-1', clave: 'A', descripcion: 'Uno', tipo: 'perdidaCotizacion', activo: true },
        { id: 'm-2', clave: 'B', descripcion: 'Otro tipo', tipo: 'otro', activo: true },
        {
          id: 'm-3',
          clave: 'C',
          descripcion: 'Inactivo',
          tipo: 'perdidaCotizacion',
          activo: false,
        },
      ],
      pagina: 1,
      tamano: 200,
      total: 3,
    });
    const r = await p;
    expect(r.ok && r.valor.map((m) => m.id)).toEqual(['m-1']);
  });
});

describe('DevolucionesServicio: contrato de SPEC-VEN-003 §5.1 y SPEC-POS-001 §5.1 (IT-042)', () => {
  let api: DevolucionesServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: API, tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(DevolucionesServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('calcular: POST de solo lectura, sin clave y sin importes', () => {
    const cuerpo = {
      documentoId: 'doc-1',
      lineas: [{ lineaId: 'l-1', cantidad: 1, destino: 'vendible' as const }],
      resolucion: 'reembolso' as const,
    };
    void api.calcular(cuerpo);
    const q = ctl.expectOne(`${API}/ven/devoluciones/calcular`);
    expect(q.request.method).toBe('POST');
    expect(q.request.headers.has('Idempotency-Key')).toBe(false);
    expect(q.request.body).toEqual(cuerpo);
    q.flush({});
  });

  it('registrar devolución: cuerpo con devolucionId, motivo y version, sin importes', () => {
    const cuerpo = {
      devolucionId: 'dev-1',
      documentoId: 'doc-1',
      lineas: [{ lineaId: 'l-1', cantidad: 1, destino: 'noVendible' as const }],
      resolucion: 'saldoFavor' as const,
      motivoId: 'm-1',
      version: 3,
    };
    void api.registrarDevolucion(cuerpo, K);
    const q = ctl.expectOne(`${API}/ven/devoluciones`);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    expect(q.request.body).toEqual(cuerpo);
    q.flush({});
  });

  it('cancelar: POST /ven/documentos/{id}/cancelar con cancelacionId, motivoId y version', () => {
    void api.cancelar('doc-1', { cancelacionId: 'can-1', motivoId: 'm-1', version: 2 }, K);
    const q = ctl.expectOne(`${API}/ven/documentos/doc-1/cancelar`);
    expect(q.request.body).toEqual({ cancelacionId: 'can-1', motivoId: 'm-1', version: 2 });
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
  });

  it('reembolsar: POST /pos/reembolsos con tipo, operacionId y cada reembolso contra su pago', () => {
    const cuerpo = {
      tipo: 'devolucion' as const,
      operacionId: 'dev-1',
      documentoId: 'doc-1',
      motivoId: 'm-1',
      lineas: [{ lineaId: 'l-1', cantidad: 1, destino: 'vendible' as const }],
      version: 3,
      reembolsos: [
        { pagoId: 'p-9', compensaAPagoId: 'p-1', formaPagoId: 'EFE', importe: 50 },
        {
          pagoId: 'p-10',
          compensaAPagoId: 'p-2',
          formaPagoId: 'TAR',
          importe: 30,
          referencia: 'R-1',
        },
      ],
    };
    void api.reembolsar(cuerpo, K);
    const q = ctl.expectOne(`${API}/pos/reembolsos`);
    expect(q.request.method).toBe('POST');
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    expect(q.request.body).toEqual(cuerpo);
    q.flush({});
  });

  it('pagos reembolsables: GET con documentoTipo y documentoId; consultar pago: GET /pos/pagos/{id}', () => {
    void api.pagosReembolsables('doc-1');
    const q = ctl.expectOne((r) => r.url === `${API}/pos/reembolsos/pagos-reembolsables`);
    expect(q.request.params.get('documentoTipo')).toBe('ven.documento');
    expect(q.request.params.get('documentoId')).toBe('doc-1');
    q.flush({});
    void api.consultarPago('p-9');
    ctl.expectOne(`${API}/pos/pagos/p-9`).flush({ pagoId: 'p-9' });
  });

  it('aplicar saldo a favor: POST con aplicacionId, importe y version', () => {
    void api.aplicarSaldoFavor('doc-1', { aplicacionId: 'ap-1', importe: 40, version: 2 }, K);
    const q = ctl.expectOne(`${API}/ven/documentos/doc-1/aplicar-saldo-favor`);
    expect(q.request.body).toEqual({ aplicacionId: 'ap-1', importe: 40, version: 2 });
    q.flush({});
  });

  it('O2 (IT-267): aplicar saldo a favor va sin plazo (sin diario ni sonda); el resto de la devolución sí lo lleva', () => {
    void api.aplicarSaldoFavor('doc-1', { aplicacionId: 'ap-1', importe: 40, version: 2 }, K);
    const q = ctl.expectOne(`${API}/ven/documentos/doc-1/aplicar-saldo-favor`);
    expect(q.request.timeout).toBeUndefined();
    q.flush({});
    void api.consultarPago('pg-1');
    const p = ctl.expectOne(`${API}/pos/pagos/pg-1`);
    expect(p.request.timeout).toBeGreaterThan(0);
    p.flush({ pagoId: 'pg-1' });
  });
});
