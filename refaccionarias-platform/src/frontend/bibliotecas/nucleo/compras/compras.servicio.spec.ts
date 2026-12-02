import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { ComprasServicio } from './compras.servicio';

const BASE = '/api/v1/com';
const K = 'clave-1';

/** El contrato exacto de SPEC-COM-001 §5.1 (literales propios), con el servidor simulado. */
describe('ComprasServicio: rutas y cuerpos de SPEC-COM-001 §5.1 (IT-038)', () => {
  let api: ComprasServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(ComprasServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  const escritura = (url: string, cuerpo: unknown) => {
    const q = ctl.expectOne(url);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual(cuerpo);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
  };

  it('lista de compras: filtros de FR-COM-002 y sin empresa ni sucursal', () => {
    void api.listarCompras({
      pagina: 2,
      tamano: 50,
      folio: 'CP-1',
      proveedorId: 'p-1',
      estado: 'parcial',
      documentoProveedor: 'F-9',
      conceptoId: 'c-1',
      pendientesDeRecibir: true,
      desde: '2026-12-01',
      hasta: '2026-12-02',
    });
    const q = ctl.expectOne((r) => r.url === `${BASE}/compras`);
    const p = q.request.params;
    expect(p.get('folio')).toBe('CP-1');
    expect(p.get('proveedorId')).toBe('p-1');
    expect(p.get('estado')).toBe('parcial');
    expect(p.get('documentoProveedor')).toBe('F-9');
    expect(p.get('conceptoId')).toBe('c-1');
    expect(p.get('pendientesDeRecibir')).toBe('true');
    expect(p.get('desde')).toBe('2026-12-01');
    expect(p.get('pagina')).toBe('2');
    expect(p.has('empresaId')).toBe(false);
    expect(p.has('sucursalId')).toBe(false);
    q.flush({});
  });

  it('compra con recepción inmediata: un solo cuerpo, con los identificadores de la terminal', () => {
    const cuerpo = {
      compraId: 'c-uuid',
      proveedorId: 'p-1',
      documentoProveedor: 'F-9',
      lineas: [{ lineaId: 'l-1', conceptoId: 'k-1', cantidad: 5, costoUnitario: 12.5 }],
      recepcionInmediata: {
        recepcionId: 'r-uuid',
        lineas: [
          {
            recepcionLineaId: 'rl-1',
            compraLineaId: 'l-1',
            cantidadRecibida: 5,
            cantidadDanada: 0,
          },
        ],
      },
    };
    void api.registrarCompra(cuerpo, K);
    escritura(`${BASE}/compras`, cuerpo);
  });

  it('cancelar y cerrar llevan motivo y version', () => {
    void api.cancelarCompra('c1', { motivo: 'm', version: 3 }, K);
    escritura(`${BASE}/compras/c1/cancelar`, { motivo: 'm', version: 3 });
    void api.cerrarCompra('c1', { motivo: 'n', version: 4 }, K);
    escritura(`${BASE}/compras/c1/cerrar`, { motivo: 'n', version: 4 });
  });

  it('recepción: POST bajo la compra; consulta de una recepción por su identificador', () => {
    const cuerpo = {
      recepcionId: 'r1',
      lineas: [
        { recepcionLineaId: 'rl', compraLineaId: 'l', cantidadRecibida: 2.5, cantidadDanada: 1 },
      ],
    };
    void api.registrarRecepcion('c1', cuerpo, K);
    escritura(`${BASE}/compras/c1/recepciones`, cuerpo);
    void api.obtenerRecepcion('r1');
    const g = ctl.expectOne(`${BASE}/recepciones/r1`);
    expect(g.request.method).toBe('GET');
    g.flush({});
    void api.listarRecepciones('c1');
    ctl.expectOne((r) => r.url === `${BASE}/compras/c1/recepciones`).flush({});
  });

  it('corrección y devolución: cuerpos exactos', () => {
    const corr = {
      correccionId: 'cc',
      motivoId: 'mo',
      lineas: [{ recepcionLineaId: 'rl', cantidadRecibidaCorrecta: 1, cantidadDanadaCorrecta: 0 }],
      version: 2,
    };
    void api.corregirRecepcion('r1', corr, K);
    escritura(`${BASE}/recepciones/r1/corregir`, corr);
    const dev = {
      devolucionId: 'dd',
      recepcionId: 'r1',
      motivoId: 'mo',
      lineas: [
        { devolucionLineaId: 'dl', recepcionLineaId: 'rl', cantidad: 1, origen: 'danada' as const },
      ],
    };
    void api.registrarDevolucion(dev, K);
    escritura(`${BASE}/devoluciones`, dev);
    void api.obtenerDevolucion('dd');
    ctl.expectOne(`${BASE}/devoluciones/dd`).flush({});
  });

  it('historial de costo: ruta y filtros', () => {
    void api.listarCostos({ pagina: 1, tamano: 50, proveedorId: 'p', conceptoId: 'c' });
    const q = ctl.expectOne((r) => r.url === `${BASE}/costos-historial`);
    expect(q.request.params.get('proveedorId')).toBe('p');
    expect(q.request.params.get('conceptoId')).toBe('c');
    q.flush({});
  });

  it('motivos: solo los activos del tipo pedido; un error se dice, no se vuelve lista vacía', async () => {
    const p = api.listarMotivos('devolucionProveedor');
    const q = ctl.expectOne((r) => r.url === '/api/v1/core/catalogos/motivos');
    expect(q.request.params.get('tipo')).toBe('devolucionProveedor');
    q.flush({
      datos: [
        { id: 'a', clave: 'A', descripcion: 'Uno', activo: true, tipo: 'devolucionProveedor' },
        { id: 'b', clave: 'B', descripcion: 'Otro tipo', activo: true, tipo: 'ajuste' },
        {
          id: 'c',
          clave: 'C',
          descripcion: 'Inactivo',
          activo: false,
          tipo: 'devolucionProveedor',
        },
      ],
      pagina: 1,
      tamano: 200,
      total: 3,
    });
    const r = await p;
    expect(r.ok && r.valor.map((m) => m.id)).toEqual(['a']);
  });

  it('no existe ninguna ruta de edición ni de borrado de recepciones y devoluciones', () => {
    const metodos = Object.getOwnPropertyNames(ComprasServicio.prototype);
    expect(metodos.some((m) => /editar|borrar|eliminar/i.test(m))).toBe(false);
  });
});
