import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { PosServicio, sinEsperadoSiAbierto } from './pos.servicio';
import type { Turno } from './pos.tipos';

const BASE = '/api/v1/pos';
const K = 'clave-1';

const TURNO = {
  id: 't-1',
  caja: { id: 'cj-1', clave: 'C1', nombre: 'Caja de prueba' },
  cajero: { id: 'u-1', nombre: 'Cajera de prueba' },
  estado: 'abierto',
  abiertoEn: '2026-12-02T09:00:00-06:00',
  fondoInicial: 500,
  reaperturas: 0,
  deDiaAnterior: false,
  resumen: { cobros: 3, pendientesCapturados: 1 },
  version: 2,
} as const;

/** El contrato exacto de SPEC-POS-001 §5.1 (literales propios), con el servidor simulado. */
describe('PosServicio: rutas y cuerpos de SPEC-POS-001 §5.1 (IT-033)', () => {
  let api: PosServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(PosServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  const escritura = (url: string, metodo: string, cuerpo: unknown, respuesta: object = {}) => {
    const q = ctl.expectOne(url);
    expect(q.request.method).toBe(metodo);
    expect(q.request.body).toEqual(cuerpo);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush(respuesta);
  };

  it('cobrar una venta: POST /pos/ventas con pagos[], sin turno, cajero, empresa ni sucursal', () => {
    const cuerpo = {
      documentoId: 'doc-1',
      lineas: [{ lineaId: 'l-1', conceptoId: 'c-1', cantidad: 1 }],
      totalEsperado: 314.24,
      aCredito: false,
      pagos: [{ pagoId: 'pg-1', formaPagoId: 'efectivo', importe: 500 }],
    };
    void api.cobrarVenta(cuerpo, K);
    escritura(`${BASE}/ventas`, 'POST', cuerpo);
    for (const prohibido of ['turnoId', 'cajeroId', 'empresaId', 'sucursalId', 'vendedorId'])
      expect(Object.keys(cuerpo)).not.toContain(prohibido);
  });

  it('cobrar un documento: POST /pos/cobros con documentoTipo, documentoId y pagos', () => {
    const cuerpo = {
      documentoTipo: 'ven.documento' as const,
      documentoId: 'doc-9',
      pagos: [{ pagoId: 'pg-2', formaPagoId: 'tarjeta', importe: 100, referencia: 'AUT123' }],
    };
    void api.cobrarDocumento(cuerpo, K);
    escritura(`${BASE}/cobros`, 'POST', cuerpo);
  });

  it('consultar un pago y recuperar una venta en espera (DELETE) son lecturas del servidor', () => {
    void api.consultarPago('pg 1');
    expect(ctl.expectOne(`${BASE}/pagos/pg%201`).request.method).toBe('GET');
    void api.recuperarDeEspera('ve-1');
    const d = ctl.expectOne(`${BASE}/ventas-espera/ve-1`);
    expect(d.request.method).toBe('DELETE');
    d.flush({});
  });

  it('turnos: abrir con cajaId y fondoInicial; movimientos, arqueo, corte y reapertura con su identificador', () => {
    void api.abrirTurno({ cajaId: 'cj-1', fondoInicial: 500 }, K);
    escritura(`${BASE}/turnos`, 'POST', { cajaId: 'cj-1', fondoInicial: 500 }, TURNO);
    void api.registrarMovimiento(
      't-1',
      { movimientoId: 'mv-1', tipo: 'retiro', importe: 200, motivoId: 'mo-1' },
      K,
    );
    escritura(`${BASE}/turnos/t-1/movimientos`, 'POST', {
      movimientoId: 'mv-1',
      tipo: 'retiro',
      importe: 200,
      motivoId: 'mo-1',
    });
    void api.hacerArqueo(
      't-1',
      { arqueoId: 'aq-1', declarado: [{ formaPagoId: 'efectivo', importe: 10 }] },
      K,
    );
    escritura(`${BASE}/turnos/t-1/arqueo`, 'POST', {
      arqueoId: 'aq-1',
      declarado: [{ formaPagoId: 'efectivo', importe: 10 }],
    });
    void api.hacerCorte(
      't-1',
      { corteId: 'ct-1', declarado: [{ formaPagoId: 'efectivo', importe: 10 }], version: 2 },
      K,
    );
    escritura(`${BASE}/turnos/t-1/corte`, 'POST', {
      corteId: 'ct-1',
      declarado: [{ formaPagoId: 'efectivo', importe: 10 }],
      version: 2,
    });
    void api.reabrirTurno('t-1', { motivo: 'error de captura', version: 3 }, K);
    escritura(`${BASE}/turnos/t-1/reabrir`, 'POST', { motivo: 'error de captura', version: 3 });
  });

  it('cajas: PUT solo con lo que cambió y version; la clave no se edita', () => {
    void api.crearCaja({ clave: 'C1', nombre: 'Caja uno' }, K);
    escritura(`${BASE}/cajas`, 'POST', { clave: 'C1', nombre: 'Caja uno' });
    void api.editarCaja('cj-1', { activa: false, version: 5 }, K);
    escritura(`${BASE}/cajas/cj-1`, 'PUT', { activa: false, version: 5 });
  });

  it('el comprobante pide copia y formato; una reimpresión es copia=true', () => {
    void api.comprobante('doc-1', true, '58');
    const q = ctl.expectOne((r) => r.url === `${BASE}/comprobantes/doc-1`);
    expect(q.request.params.get('copia')).toBe('true');
    expect(q.request.params.get('formato')).toBe('58');
    q.flush({});
  });

  it('CP_POS_57: el comprobante manda un reembolso por pago pedido, y ninguno sin lista o con lista vacía', () => {
    void api.comprobante('doc-1', false, '80', ['pago-a', 'pago-b']);
    const con = ctl.expectOne((r) => r.url === `${BASE}/comprobantes/doc-1`);
    expect(con.request.params.getAll('reembolso')).toEqual(['pago-a', 'pago-b']);
    expect(con.request.urlWithParams).toContain('reembolso=pago-a&reembolso=pago-b');
    con.flush({});
    for (const lista of [undefined, []]) {
      void api.comprobante('doc-1', true, '80', lista);
      const sin = ctl.expectOne((r) => r.url === `${BASE}/comprobantes/doc-1`);
      expect(sin.request.params.has('reembolso')).toBe(false);
      sin.flush({});
    }
  });

  it('formas de pago y motivos: del catálogo de CORE; los inactivos y los de otro tipo no entran', async () => {
    const f = api.listarFormasDePago();
    ctl
      .expectOne((r) => r.url === '/api/v1/core/catalogos/formas-pago')
      .flush({
        datos: [
          { id: '1', clave: 'EFE', descripcion: 'Efectivo', activo: true, tipo: 'efectivo' },
          { id: '2', clave: 'OLD', descripcion: 'Vieja', activo: false },
        ],
      });
    expect((await f).ok && (await f)).toBeTruthy();
    const fr = await f;
    expect(fr.ok && fr.valor.map((x) => x.clave)).toEqual(['EFE']);
    const m = api.listarMotivosDeCaja();
    const q = ctl.expectOne((r) => r.url === '/api/v1/core/catalogos/motivos');
    expect(q.request.params.get('tipo')).toBe('movimientoCaja');
    q.flush({
      datos: [
        { id: 'a', clave: 'A', descripcion: 'Uno', activo: true, tipo: 'movimientoCaja' },
        { id: 'b', clave: 'B', descripcion: 'Otro', activo: true, tipo: 'inventario' },
      ],
    });
    const mr = await m;
    expect(mr.ok && mr.valor.map((x) => x.id)).toEqual(['a']);
  });

  describe('corte ciego (criterio 5; FR-POS-007): lo esperado no entra a la memoria con el turno abierto', () => {
    const CON_ESPERADO = {
      ...TURNO,
      resumen: { ...TURNO.resumen, esperado: [{ formaPagoId: 'efectivo', importe: 1234.56 }] },
    };

    it('el turno actual abierto pierde el esperado aunque el servidor lo mande', async () => {
      const p = api.turnoActual();
      ctl.expectOne(`${BASE}/turnos/actual`).flush(CON_ESPERADO);
      const r = await p;
      expect(r.ok && JSON.stringify(r.valor)).not.toContain('1234.56');
      expect(r.ok && r.valor?.resumen).toEqual({ cobros: 3, pendientesCapturados: 1 });
    });

    it('abrir, leer y listar turnos abiertos tampoco lo conservan', async () => {
      const a = api.abrirTurno({ cajaId: 'cj-1', fondoInicial: 500 }, K);
      ctl.expectOne(`${BASE}/turnos`).flush(CON_ESPERADO);
      expect(JSON.stringify((await a).ok && (await a))).not.toContain('1234.56');
      const o = api.obtenerTurno('t-1');
      ctl.expectOne(`${BASE}/turnos/t-1`).flush(CON_ESPERADO);
      expect(JSON.stringify(await o)).not.toContain('1234.56');
      const l = api.listarTurnos({ pagina: 1, tamano: 50 });
      ctl.expectOne((r) => r.url === `${BASE}/turnos`).flush({ datos: [CON_ESPERADO], total: 1 });
      expect(JSON.stringify(await l)).not.toContain('1234.56');
    });

    it('un arqueo devuelve solo lo declarado: sin esperado ni diferencia', async () => {
      const p = api.hacerArqueo('t-1', { arqueoId: 'aq-1', declarado: [] }, K);
      ctl.expectOne(`${BASE}/turnos/t-1/arqueo`).flush({
        id: 'aq-1',
        tipo: 'arqueo',
        declaradoEn: '2026-12-02T10:00:00-06:00',
        declarado: [{ formaPagoId: 'efectivo', importe: 10 }],
        esperado: [{ formaPagoId: 'efectivo', importe: 1234.56 }],
        diferencia: [{ formaPagoId: 'efectivo', importe: -1224.56 }],
      });
      const r = await p;
      expect(JSON.stringify(r)).not.toContain('1234.56');
      expect(JSON.stringify(r)).not.toContain('1224.56');
    });

    it('un turno ya cerrado conserva su esperado: es lo que el cajero ve al cerrar', () => {
      const cerrado = { ...CON_ESPERADO, estado: 'cerrado' } as unknown as Turno;
      expect(sinEsperadoSiAbierto(cerrado).resumen.esperado).toHaveLength(1);
    });

    it('sin turno abierto (404 pos.turno.no_abierto) no es un error: es «sin turno»', async () => {
      const p = api.turnoActual();
      ctl
        .expectOne(`${BASE}/turnos/actual`)
        .flush({ codigo: 'pos.turno.no_abierto' }, { status: 404, statusText: 'x' });
      expect(await p).toEqual({ ok: true, valor: null });
    });
  });
});
