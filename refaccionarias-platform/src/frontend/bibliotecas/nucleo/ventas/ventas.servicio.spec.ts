import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { VentasServicio } from './ventas.servicio';

const BASE = '/api/v1/ven';
const K = 'clave-1';

/** El contrato exacto de SPEC-VEN-001 §6.1 (literales propios), con el servidor simulado. */
describe('VentasServicio: rutas y cuerpos de SPEC-VEN-001 §6.1 (IT-033)', () => {
  let api: VentasServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(VentasServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('calcular: POST de solo lectura, sin Idempotency-Key y sin empresa, sucursal ni vendedor', () => {
    void api.calcular({
      clienteId: 'cl-1',
      lineas: [{ lineaId: 'l-1', conceptoId: 'c-1', cantidad: 3, descuentoManual: 5 }],
    });
    const q = ctl.expectOne(`${BASE}/precios/calcular`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      clienteId: 'cl-1',
      lineas: [{ lineaId: 'l-1', conceptoId: 'c-1', cantidad: 3, descuentoManual: 5 }],
    });
    expect(q.request.headers.has('Idempotency-Key')).toBe(false);
    q.flush({});
  });

  it('documento pendiente de cobro: POST /ven/documentos con la clave y el totalEsperado, sin precios', () => {
    const cuerpo = {
      documentoId: 'doc-1',
      lineas: [{ lineaId: 'l-1', conceptoId: 'c-1', cantidad: 3 }],
      totalEsperado: 306.24,
      aCredito: false,
    };
    void api.confirmarPendiente(cuerpo, K);
    const q = ctl.expectOne(`${BASE}/documentos`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual(cuerpo);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    expect(Object.keys(q.request.body.lineas[0])).not.toContain('precioUnitario');
    q.flush({});
  });

  it('listar documentos: solo manda los filtros con valor; consultar uno por su id', () => {
    void api.listarDocumentos({
      pagina: 2,
      tamano: 50,
      folio: 'A-000123',
      estado: 'confirmado',
      pendienteDeCobro: true,
    });
    const l = ctl.expectOne((r) => r.url === `${BASE}/documentos`);
    expect(l.request.params.get('folio')).toBe('A-000123');
    expect(l.request.params.get('estado')).toBe('confirmado');
    expect(l.request.params.get('pendienteDeCobro')).toBe('true');
    expect(l.request.params.has('clienteId')).toBe(false);
    l.flush({});
    void api.obtenerDocumento('doc 1/x');
    expect(ctl.expectOne(`${BASE}/documentos/doc%201%2Fx`).request.method).toBe('GET');
  });

  it('IT-620: consumos por unidad: GET con cliente, unidad y días; sin unidad no la manda', () => {
    void api.consultarConsumosPorUnidad({
      pagina: 3,
      tamano: 25,
      clienteId: 'cl-7',
      unidadId: 'un-4',
      desde: '2026-11-01',
      hasta: '2026-11-30',
    });
    const q = ctl.expectOne((r) => r.url === `${BASE}/consumos-por-unidad`);
    expect(q.request.method).toBe('GET');
    expect(q.request.params.toString()).toBe(
      'pagina=3&tamano=25&clienteId=cl-7&unidadId=un-4&desde=2026-11-01&hasta=2026-11-30',
    );
    q.flush({});
    void api.consultarConsumosPorUnidad({
      pagina: 1,
      tamano: 50,
      clienteId: 'cl-7',
      desde: '2026-11-01',
      hasta: '2026-11-01',
    });
    const s = ctl.expectOne((r) => r.url === `${BASE}/consumos-por-unidad`);
    expect(s.request.params.has('unidadId')).toBe(false);
    s.flush({});
  });

  it('no hay editar ni borrar un documento: el servicio no los ofrece (BR-CORE-005)', () => {
    const metodos = Object.getOwnPropertyNames(Object.getPrototypeOf(api));
    expect(metodos.filter((m) => /editarDoc|borrarDoc|cancelar/i.test(m))).toEqual([]);
  });

  it('reglas de descuento: filtros, alta y PUT con version solo con lo que cambió', () => {
    void api.listarReglas({ pagina: 1, tamano: 50, tipo: 'volumen', activa: true });
    const l = ctl.expectOne((r) => r.url === `${BASE}/reglas-descuento`);
    expect(l.request.params.get('tipo')).toBe('volumen');
    expect(l.request.params.get('activa')).toBe('true');
    l.flush({});
    const nueva = {
      tipo: 'volumen' as const,
      nombre: 'Regla de prueba',
      cantidadMinima: 10,
      porcentaje: 8,
      vigenteDesde: '2026-12-01',
    };
    void api.crearRegla(nueva, K);
    const c = ctl.expectOne(`${BASE}/reglas-descuento`);
    expect(c.request.method).toBe('POST');
    expect(c.request.body).toEqual(nueva);
    expect(c.request.headers.get('Idempotency-Key')).toBe(K);
    c.flush({});
    void api.editarRegla('r-1', { activa: false, version: 4 }, K);
    const p = ctl.expectOne(`${BASE}/reglas-descuento/r-1`);
    expect(p.request.method).toBe('PUT');
    expect(p.request.body).toEqual({ activa: false, version: 4 });
    p.flush({});
  });

  it('un 422 con código propio se explica con el texto de VEN y conserva el cuerpo (calculo, lineas)', async () => {
    const p = api.confirmarPendiente(
      { documentoId: 'd', lineas: [], totalEsperado: 1, aCredito: false },
      K,
    );
    ctl
      .expectOne(`${BASE}/documentos`)
      .flush(
        { codigo: 'ven.calculo.desactualizado', calculo: { totales: { total: 9 } } },
        { status: 422, statusText: 'x' },
      );
    const r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) {
      expect(r.error.mensaje).toContain('El total cambió');
      expect((r.error.cuerpo?.['calculo'] as { totales: { total: number } }).totales.total).toBe(9);
    }
  });
});
