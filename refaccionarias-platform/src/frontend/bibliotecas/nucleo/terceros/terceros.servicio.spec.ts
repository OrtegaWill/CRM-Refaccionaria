import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { TercerosServicio } from './terceros.servicio';

const BASE = '/api/v1/ter';
const K = 'clave-1';

/** El contrato exacto de SPEC-TER-001 §5.1, con el servidor simulado. */
describe('TercerosServicio: rutas y cuerpos de SPEC-TER-001 §5.1 (IT-024)', () => {
  let api: TercerosServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(TercerosServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('lista de terceros: pagina, tamano y filtros; nunca empresa ni sucursal (BR-CORE-001)', () => {
    void api.listarTerceros({ pagina: 2, tamano: 50, q: 'ana', rol: 'cliente', incompleto: true });
    const q = ctl.expectOne((r) => r.url === `${BASE}/terceros`);
    expect(q.request.params.get('pagina')).toBe('2');
    expect(q.request.params.get('tamano')).toBe('50');
    expect(q.request.params.get('q')).toBe('ana');
    expect(q.request.params.get('rol')).toBe('cliente');
    expect(q.request.params.get('incompleto')).toBe('true');
    expect(q.request.params.has('empresaId')).toBe(false);
    expect(q.request.params.has('sucursalId')).toBe(false);
    q.flush({});
  });

  it('alta rápida: POST con nombre y teléfono y Idempotency-Key', () => {
    void api.crearTercero({ nombre: 'Ana', telefono: '5551' }, K);
    const q = ctl.expectOne(`${BASE}/terceros`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ nombre: 'Ana', telefono: '5551' });
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
  });

  it('PUT del tercero lleva version', () => {
    void api.editarTercero('t1', { nombre: 'Ana', version: 3 }, K);
    const q = ctl.expectOne(`${BASE}/terceros/t1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ nombre: 'Ana', version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
  });

  it('acciones: roles, inactivar, reactivar y bloquear llevan version en el cuerpo', () => {
    void api.agregarRol('t1', 'proveedor', 4, K);
    expect(ctl.expectOne(`${BASE}/terceros/t1/roles`).request.body).toEqual({
      rol: 'proveedor',
      version: 4,
    });
    void api.inactivar('t1', 'duplicado', 4, K);
    expect(ctl.expectOne(`${BASE}/terceros/t1/inactivar`).request.body).toEqual({
      motivo: 'duplicado',
      version: 4,
    });
    void api.reactivar('t1', 4, K);
    expect(ctl.expectOne(`${BASE}/terceros/t1/reactivar`).request.body).toEqual({ version: 4 });
    void api.bloquear(
      't1',
      { bloqueadoVentas: true, bloqueadoCompras: false, motivo: 'mora', version: 4 },
      K,
    );
    expect(ctl.expectOne(`${BASE}/terceros/t1/bloquear`).request.body).toEqual({
      bloqueadoVentas: true,
      bloqueadoCompras: false,
      motivo: 'mora',
      version: 4,
    });
  });

  it('quitar un rol: DELETE con ?version= y clave; el tercero no se borra (BR-TER-002)', () => {
    void api.quitarRol('t1', 'prospecto', 4, K);
    const q = ctl.expectOne((r) => r.url === `${BASE}/terceros/t1/roles/prospecto`);
    expect(q.request.method).toBe('DELETE');
    expect(q.request.params.get('version')).toBe('4');
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
    // No hay método que borre un tercero ni una unidad.
    expect(Object.getOwnPropertyNames(TercerosServicio.prototype)).not.toContain('borrarTercero');
    expect(Object.getOwnPropertyNames(TercerosServicio.prototype)).not.toContain('borrarUnidad');
  });

  it('buscar-duplicados es una consulta con POST y no lleva Idempotency-Key', () => {
    void api.buscarDuplicados({ nombre: 'Ana', telefono: '5551', excluirId: 't9' });
    const q = ctl.expectOne(`${BASE}/terceros/buscar-duplicados`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ nombre: 'Ana', telefono: '5551', excluirId: 't9' });
    expect(q.request.headers.has('Idempotency-Key')).toBe(false);
    q.flush({ coincidencias: [] });
  });

  it('contactos y direcciones: GET ?activo, POST, PUT con version y DELETE lógico con ?version=', () => {
    void api.listarContactos('t1', true);
    const g = ctl.expectOne((r) => r.url === `${BASE}/terceros/t1/contactos`);
    expect(g.request.params.get('activo')).toBe('true');
    g.flush({ datos: [] });
    void api.crearContacto('t1', { nombre: 'Luis', telefono: '5' }, K);
    expect(ctl.expectOne(`${BASE}/terceros/t1/contactos`).request.method).toBe('POST');
    void api.editarContacto('t1', 'c1', { nombre: 'Luis', esPrincipal: true, version: 2 }, K);
    const p = ctl.expectOne(`${BASE}/terceros/t1/contactos/c1`);
    expect(p.request.method).toBe('PUT');
    expect(p.request.body.version).toBe(2);
    void api.borrarContacto('t1', 'c1', 2, K);
    const d = ctl.expectOne(
      (r) => r.url === `${BASE}/terceros/t1/contactos/c1` && r.method === 'DELETE',
    );
    expect(d.request.params.get('version')).toBe('2');
    void api.borrarDireccion('t1', 'd1', 5, K);
    const dd = ctl.expectOne((r) => r.url === `${BASE}/terceros/t1/direcciones/d1`);
    expect(dd.request.method).toBe('DELETE');
    expect(dd.request.params.get('version')).toBe('5');
  });

  it('condiciones: GET y PUT con los bloques; ids con caracteres raros se codifican', () => {
    void api.obtenerCondiciones('a/b');
    ctl.expectOne(`${BASE}/terceros/a%2Fb/condiciones`).flush({});
    void api.editarCondiciones('t1', { cliente: { version: 1 } as never }, K);
    const q = ctl.expectOne(`${BASE}/terceros/t1/condiciones`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ cliente: { version: 1 } });
  });

  it('historial: filtros opcionales', () => {
    void api.obtenerHistorial('t1', { pagina: 1, tamano: 20, modulo: 'ven' });
    const q = ctl.expectOne((r) => r.url === `${BASE}/terceros/t1/historial`);
    expect(q.request.params.get('modulo')).toBe('ven');
    q.flush({ secciones: [] });
  });

  it('unidades: filtros, alta, PUT con version, propietarios y listas auxiliares', () => {
    void api.listarUnidades({ pagina: 1, tamano: 50, identificador: 'AB-1', clienteId: 'c1' });
    const l = ctl.expectOne((r) => r.url === `${BASE}/unidades`);
    expect(l.request.params.get('identificador')).toBe('AB-1');
    expect(l.request.params.get('clienteId')).toBe('c1');
    l.flush({});
    void api.crearUnidad(
      { tipoUnidadId: 'tu', identificador: 'AB-1', descripcion: 'x', propietarioId: 'c1' },
      K,
    );
    expect(ctl.expectOne(`${BASE}/unidades`).request.method).toBe('POST');
    void api.editarUnidad('u1', { estado: 'activa', version: 7 }, K);
    expect(ctl.expectOne(`${BASE}/unidades/u1`).request.body).toEqual({
      estado: 'activa',
      version: 7,
    });
    void api.listarPropietarios('u1');
    ctl.expectOne(`${BASE}/unidades/u1/propietarios`).flush([]);
    void api.listarClasificaciones();
    ctl.expectOne((r) => r.url === `${BASE}/clasificaciones`).flush({});
    void api.listarTiposDeUnidad();
    ctl.expectOne((r) => r.url === `${BASE}/tipos-unidad`).flush({});
  });

  it('BR-TER-004 cambiar propietario: POST con nuevoPropietarioId, motivo, version y Idempotency-Key', () => {
    void api.cambiarPropietario('u1', { nuevoPropietarioId: 't2', motivo: 'Venta', version: 7 }, K);
    const q = ctl.expectOne(`${BASE}/unidades/u1/cambiar-propietario`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ nuevoPropietarioId: 't2', motivo: 'Venta', version: 7 });
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
  });

  it('un 409 de duplicado conserva su cuerpo y se explica con el texto de TER', async () => {
    const p = api.crearTercero({ nombre: 'Ana' }, K);
    ctl
      .expectOne(`${BASE}/terceros`)
      .flush(
        { codigo: 'ter.tercero.posible_duplicado', coincidencias: [{ tercero: { id: 't9' } }] },
        { status: 409, statusText: 'Conflict' },
      );
    const r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) {
      expect(r.error.codigo).toBe('ter.tercero.posible_duplicado');
      expect(r.error.mensaje).toContain('ficha parecida');
      expect((r.error.cuerpo as { coincidencias: unknown[] }).coincidencias).toHaveLength(1);
    }
  });
});
