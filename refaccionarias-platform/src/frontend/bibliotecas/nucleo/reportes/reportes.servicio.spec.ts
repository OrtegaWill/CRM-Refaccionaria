import { HttpHeaders, HttpResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { claveVisible, claveVisibleEn } from './costos';
import { periodoDe, periodoEnPalabras } from './periodos';
import { nombreDeArchivo, ReportesServicio } from './reportes.servicio';

const BASE = '/api/v1/rep';

/** El contrato exacto de SPEC-REP-001 §6.1 (literales propios), con el servidor simulado. */
describe('ReportesServicio: rutas y parámetros de SPEC-REP-001 §6.1 (IT-057)', () => {
  let api: ReportesServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(ReportesServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('lista: GET /rep sin parámetros', () => {
    void api.listar();
    const q = ctl.expectOne(BASE);
    expect(q.request.method).toBe('GET');
    expect(q.request.params.keys()).toEqual([]);
    q.flush({ datos: [], hoy: '2026-12-03' });
  });

  it('consulta: filtros, orden, página y tamaño; nunca empresa ni sucursal; vacíos no viajan', async () => {
    const p = api.consultar({
      reporte: 'ventas',
      filtros: { desde: '2026-12-01', hasta: '2026-12-07', agrupar: 'vendedor', vendedorId: '' },
      orden: '-ventaNeta',
      pagina: 2,
      tamano: 50,
    });
    const q = ctl.expectOne((r) => r.url === `${BASE}/ventas`);
    const m = q.request.params;
    expect(m.get('desde')).toBe('2026-12-01');
    expect(m.get('hasta')).toBe('2026-12-07');
    expect(m.get('agrupar')).toBe('vendedor');
    expect(m.get('orden')).toBe('-ventaNeta');
    expect(m.get('pagina')).toBe('2');
    expect(m.get('tamano')).toBe('50');
    expect(m.has('vendedorId')).toBe(false);
    expect(m.has('empresaId')).toBe(false);
    expect(m.has('sucursalId')).toBe(false);
    expect(m.has('formato')).toBe(false);
    q.flush({});
    await p;
  });

  it('exportar: formato y sin pagina ni tamano; 200 trae el archivo con el nombre del servidor', async () => {
    const p = api.exportar('ventas', { desde: '2026-12-01', hasta: '2026-12-07' }, 'xlsx');
    const q = ctl.expectOne((r) => r.url === `${BASE}/ventas`);
    expect(q.request.params.get('formato')).toBe('xlsx');
    expect(q.request.params.has('pagina')).toBe(false);
    expect(q.request.params.has('tamano')).toBe(false);
    expect(q.request.responseType).toBe('blob');
    q.flush(new Blob(['x']), {
      headers: {
        'Content-Disposition': 'attachment; filename="ventas_S1_2026-12-01_2026-12-07.xlsx"',
      },
    });
    const r = await p;
    expect(r.ok && r.valor.tipo === 'archivo' && r.valor.nombre).toBe(
      'ventas_S1_2026-12-01_2026-12-07.xlsx',
    );
  });

  it('exportar: 202 trae el id de la exportación', async () => {
    const p = api.exportar('ventas', { desde: '2026-12-01', hasta: '2026-12-07' }, 'pdf');
    ctl
      .expectOne((r) => r.url === `${BASE}/ventas`)
      .flush(new Blob([JSON.stringify({ exportacionId: 'e-1', estado: 'pendiente' })]), {
        status: 202,
        statusText: 'Accepted',
      });
    const r = await p;
    expect(r.ok && r.valor).toEqual({
      tipo: 'segundoPlano',
      exportacionId: 'e-1',
      estado: 'pendiente',
    });
  });

  it('exportar: un 422 llega con su código y su cuerpo aunque la petición pida un archivo', async () => {
    const p = api.exportar('ventas', { desde: '2026-01-01', hasta: '2026-12-31' }, 'xlsx');
    ctl
      .expectOne((r) => r.url === `${BASE}/ventas`)
      .flush(
        new Blob([
          JSON.stringify({
            codigo: 'rep.exportacion.demasiadas_filas',
            filas: 300000,
            maximo: 200000,
          }),
        ]),
        {
          status: 422,
          statusText: 'Unprocessable',
        },
      );
    const r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) {
      expect(r.error.codigo).toBe('rep.exportacion.demasiadas_filas');
      expect(r.error.mensaje).toBe(
        'El reporte tiene demasiadas filas para un archivo. Acota el periodo o los filtros.',
      );
      expect(r.error.cuerpo?.['maximo']).toBe(200000);
    }
  });

  it('exportaciones: lista, estado y archivo en sus rutas', async () => {
    void api.listarExportaciones(1, 20);
    const l = ctl.expectOne((r) => r.url === `${BASE}/exportaciones`);
    expect(l.request.params.get('pagina')).toBe('1');
    l.flush({ datos: [], hoy: '2026-12-03' });
    void api.obtenerExportacion('e-1');
    ctl.expectOne(`${BASE}/exportaciones/e-1`).flush({});
    const d = api.descargarExportacion('e-1');
    const q = ctl.expectOne(`${BASE}/exportaciones/e-1/archivo`);
    q.flush(new Blob([JSON.stringify({ codigo: 'rep.exportacion.caducada' })]), {
      status: 410,
      statusText: 'Gone',
    });
    const r = await d;
    expect(!r.ok && r.error.mensaje).toBe('El archivo caducó. Vuelve a pedirlo.');
  });
});

describe('Atajos de periodo (SPEC-REP-001 §6.1 punto 6)', () => {
  // 2026-12-03 es jueves.
  it('hoy, ayer, semana (lunes a hoy), mes y mes anterior', () => {
    expect(periodoDe('hoy', '2026-12-03')).toEqual({ desde: '2026-12-03', hasta: '2026-12-03' });
    expect(periodoDe('ayer', '2026-12-03')).toEqual({ desde: '2026-12-02', hasta: '2026-12-02' });
    expect(periodoDe('semana', '2026-12-03')).toEqual({ desde: '2026-11-30', hasta: '2026-12-03' });
    expect(periodoDe('mes', '2026-12-03')).toEqual({ desde: '2026-12-01', hasta: '2026-12-03' });
    expect(periodoDe('mesAnterior', '2026-12-03')).toEqual({
      desde: '2026-11-01',
      hasta: '2026-11-30',
    });
  });
  it('cruza año y bisiesto', () => {
    expect(periodoDe('ayer', '2027-01-01')).toEqual({ desde: '2026-12-31', hasta: '2026-12-31' });
    expect(periodoDe('mesAnterior', '2027-01-15')).toEqual({
      desde: '2026-12-01',
      hasta: '2026-12-31',
    });
    expect(periodoDe('mesAnterior', '2028-03-10')).toEqual({
      desde: '2028-02-01',
      hasta: '2028-02-29',
    });
  });
  it('en palabras', () => {
    expect(periodoEnPalabras('2026-12-01', '2026-12-07')).toBe('1 al 7 de diciembre');
    expect(periodoEnPalabras('2026-12-03', '2026-12-03')).toBe('3 de diciembre');
  });
});

describe('Claves de costo (criterio 2)', () => {
  it('sin permiso de costo se ocultan costo y margen, pero no el precio de lista', () => {
    for (const k of [
      'costo',
      'margen',
      'margenPorcentaje',
      'costoUnitario',
      'valor',
      'ventaSinCosto',
    ])
      expect(claveVisible(k, false)).toBe(false);
    expect(claveVisible('precioLista', false)).toBe(true);
    expect(claveVisible('margen', true)).toBe(true);
  });

  it('IT-472: los importes de compras se ocultan solo en los reportes de compras', () => {
    for (const r of ['compras-proveedor', 'pendientes-recibir', 'ordenes-abiertas'])
      for (const k of ['importeRecibido', 'importeDevuelto', 'importe'])
        expect(claveVisibleEn(r, k, false)).toBe(false);
    // `importe` es genérico: en otro reporte se ve aunque no haya permiso de costo.
    expect(claveVisibleEn('ventas-por-dia', 'importe', false)).toBe(true);
    expect(claveVisibleEn('ventas-por-dia', 'importeRecibido', false)).toBe(true);
    // Con permiso de costo se ven en todos; el costo común sigue oculto en cualquier reporte sin permiso.
    expect(claveVisibleEn('compras-proveedor', 'importe', true)).toBe(true);
    expect(claveVisibleEn('ventas-por-dia', 'costoUnitario', false)).toBe(false);
  });

  describe('nombreDeArchivo', () => {
    const con = (d: string | null) =>
      nombreDeArchivo(
        new HttpResponse<Blob>({
          headers: new HttpHeaders(d === null ? {} : { 'Content-Disposition': d }),
        }),
        'alterno.xlsx',
      );
    it('un % suelto no rompe: se queda tal cual', () => {
      expect(con('attachment; filename="ventas_100%.xlsx"')).toBe('ventas_100%.xlsx');
    });
    it('se limpia de rutas', () => {
      expect(con('attachment; filename="../../x"')).toBe('x');
      expect(con('attachment; filename="..\\..\\y.xlsx"')).toBe('y.xlsx');
    });
    it('sin nombre, o solo rutas y control, vale el alterno', () => {
      expect(con(null)).toBe('alterno.xlsx');
      expect(con('attachment; filename=""')).toBe('alterno.xlsx');
      expect(con("attachment; filename*=UTF-8''%0A%00")).toBe('alterno.xlsx');
    });
  });
});
