import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { CatalogoServicio } from './catalogo.servicio';

const BASE = '/api/v1/cat';
const K = 'clave-1';

/** El contrato exacto de SPEC-CAT-001 §5.1, con el servidor simulado. */
describe('CatalogoServicio: rutas y cuerpos de SPEC-CAT-001 §5.1 (IT-024)', () => {
  let api: CatalogoServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(CatalogoServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('conceptos: búsqueda con filtros, alta, PUT con version, desactivar y reactivar con version', () => {
    void api.listarConceptos({
      pagina: 1,
      tamano: 50,
      q: 'filtro',
      tipo: 'producto',
      codigo: 'A1',
    });
    const l = ctl.expectOne((r) => r.url === `${BASE}/conceptos`);
    expect(l.request.params.get('q')).toBe('filtro');
    expect(l.request.params.get('tipo')).toBe('producto');
    expect(l.request.params.get('codigo')).toBe('A1');
    expect(l.request.params.has('empresaId')).toBe(false);
    l.flush({});
    void api.crearConcepto({ tipo: 'producto', codigo: 'A1', nombre: 'x', unidadMedidaId: 'u' }, K);
    const c = ctl.expectOne(`${BASE}/conceptos`);
    expect(c.request.method).toBe('POST');
    expect(c.request.headers.get('Idempotency-Key')).toBe(K);
    void api.editarConcepto('c1', { nombre: 'y', version: 2 }, K);
    expect(ctl.expectOne(`${BASE}/conceptos/c1`).request.body).toEqual({ nombre: 'y', version: 2 });
    void api.desactivarConcepto('c1', 'descontinuado por el proveedor', 2, K);
    expect(ctl.expectOne(`${BASE}/conceptos/c1/desactivar`).request.body).toEqual({
      motivo: 'descontinuado por el proveedor',
      version: 2,
    });
    void api.reactivarConcepto('c1', 3, K);
    expect(ctl.expectOne(`${BASE}/conceptos/c1/reactivar`).request.body).toEqual({ version: 3 });
    void api.historialDeConcepto('c1', { pagina: 1, tamano: 50 });
    ctl.expectOne((r) => r.url === `${BASE}/conceptos/c1/historial`).flush({});
  });

  it('clasificaciones: categorias, marcas y unidades con el mismo contrato; sin DELETE', () => {
    for (const n of ['categorias', 'marcas', 'unidades'] as const) {
      void api.listarClasificacion(n, { pagina: 1, tamano: 50 });
      ctl.expectOne((r) => r.url === `${BASE}/${n}`).flush({});
      void api.crearClasificacion(n, { clave: 'k', nombre: 'n' }, K);
      expect(ctl.expectOne(`${BASE}/${n}`).request.method).toBe('POST');
      void api.editarClasificacion(n, 'x1', { activo: false, version: 1 }, K);
      const p = ctl.expectOne(`${BASE}/${n}/x1`);
      expect(p.request.method).toBe('PUT');
      expect(p.request.body).toEqual({ activo: false, version: 1 });
    }
    const metodos = Object.getOwnPropertyNames(CatalogoServicio.prototype);
    expect(metodos.filter((m) => /borrar|eliminar/i.test(m))).toEqual([]);
  });

  it('listas de precios: GET ?activa, POST y PUT con version', () => {
    void api.listarListas({ pagina: 1, tamano: 50, activa: true });
    const l = ctl.expectOne((r) => r.url === `${BASE}/listas-precio`);
    expect(l.request.params.get('activa')).toBe('true');
    l.flush({});
    void api.crearLista({ clave: 'MOS', nombre: 'Mostrador', monedaId: 'mxn' }, K);
    expect(ctl.expectOne(`${BASE}/listas-precio`).request.method).toBe('POST');
    void api.editarLista('l1', { activa: false, version: 4 }, K);
    expect(ctl.expectOne(`${BASE}/listas-precio/l1`).request.body).toEqual({
      activa: false,
      version: 4,
    });
  });

  it('precios: GET por concepto o lista, POST y cancelar; no hay PUT ni DELETE (BR-CAT-002)', () => {
    void api.listarPrecios({ pagina: 1, tamano: 50, conceptoId: 'c1', listaPrecioId: 'l1' });
    const l = ctl.expectOne((r) => r.url === `${BASE}/precios`);
    expect(l.request.params.get('conceptoId')).toBe('c1');
    expect(l.request.params.get('listaPrecioId')).toBe('l1');
    l.flush({});
    void api.crearPrecio({ conceptoId: 'c1', listaPrecioId: 'l1', importe: 100.5, motivo: 'm' }, K);
    const c = ctl.expectOne(`${BASE}/precios`);
    expect(c.request.method).toBe('POST');
    expect(c.request.body).toEqual({
      conceptoId: 'c1',
      listaPrecioId: 'l1',
      importe: 100.5,
      motivo: 'm',
    });
    expect(c.request.headers.get('Idempotency-Key')).toBe(K);
    void api.cancelarPrecio('p1', 'se equivocó', K);
    const x = ctl.expectOne(`${BASE}/precios/p1/cancelar`);
    expect(x.request.method).toBe('POST');
    expect(x.request.body).toEqual({ motivo: 'se equivocó' });
    const nombres = Object.getOwnPropertyNames(CatalogoServicio.prototype);
    expect(nombres).not.toContain('editarPrecio');
    expect(nombres).not.toContain('borrarPrecio');
  });

  it('cambio masivo: POST con alcance, ajuste, simular y clave de idempotencia', () => {
    const cuerpo = {
      listaPrecioId: 'l1',
      alcance: { categoriaId: 'cat' },
      ajuste: { tipo: 'porcentaje' as const, valor: 5, redondeo: '0.50' as const },
      motivo: 'alza del proveedor',
      simular: true,
    };
    void api.cambioMasivo(cuerpo, K);
    const q = ctl.expectOne(`${BASE}/precios/cambio-masivo`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual(cuerpo);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
  });

  it('importaciones: multiparte con archivo y simular obligatorio; lista y detalle', () => {
    const archivo = new File(['a'], 'plantilla.csv', { type: 'text/csv' });
    void api.importar(archivo, false, K, 'h-1');
    const q = ctl.expectOne(`${BASE}/importaciones`);
    expect(q.request.method).toBe('POST');
    const f = q.request.body as FormData;
    expect((f.get('archivo') as File).name).toBe('plantilla.csv');
    expect(f.get('simular')).toBe('false');
    expect(f.get('huella')).toBe('h-1');
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    void api.listarImportaciones({ pagina: 1, tamano: 20 });
    ctl.expectOne((r) => r.url === `${BASE}/importaciones`).flush({});
    void api.obtenerImportacion('i1', { pagina: 2, tamano: 100 });
    const d = ctl.expectOne((r) => r.url === `${BASE}/importaciones/i1`);
    expect(d.request.params.get('pagina')).toBe('2');
  });

  it('un 422 conserva su cuerpo y se explica con el texto de CAT', async () => {
    const p = api.crearPrecio({ conceptoId: 'c', listaPrecioId: 'l', importe: 1 }, K);
    ctl
      .expectOne(`${BASE}/precios`)
      .flush({ codigo: 'cat.precio.vigencia_traslape' }, { status: 422, statusText: 'x' });
    const r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) expect(r.error.mensaje).toContain('traslapa');
  });
  it('IT-600 SPEC-CAT-002 §5: política por PUT con version y precios de sucursal sin sucursalId', async () => {
    void api.listarPoliticasDeSucursal({ pagina: 1, tamano: 50, listaPrecioId: 'lista-9' });
    ctl
      .expectOne(`${BASE}/politicas-precio-sucursal?pagina=1&tamano=50&listaPrecioId=lista-9`)
      .flush({});
    void api.fijarPoliticaDeSucursal(
      { listaPrecioId: 'lista-9', variacionMaxPct: 7.5, version: 4 },
      K,
    );
    const put = ctl.expectOne(`${BASE}/politicas-precio-sucursal`);
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({
      listaPrecioId: 'lista-9',
      variacionMaxPct: 7.5,
      version: 4,
    });
    expect(put.request.headers.get('Idempotency-Key')).toBe(K);
    put.flush({});

    void api.listarPreciosDeSucursal({ pagina: 2, tamano: 25, conceptoId: 'conc-3' });
    ctl.expectOne(`${BASE}/precios-sucursal?pagina=2&tamano=25&conceptoId=conc-3`).flush({});
    void api.listarPreciosFueraDePolitica({ pagina: 3, tamano: 20 });
    const fuera = ctl.expectOne(`${BASE}/precios-sucursal/fuera-de-politica?pagina=3&tamano=20`);
    expect(fuera.request.method).toBe('GET');
    fuera.flush({});
    void api.crearPrecioDeSucursal(
      {
        conceptoId: 'conc-3',
        listaPrecioId: 'lista-9',
        importe: 95.5,
        motivo: 'competencia local',
      },
      K,
    );
    const post = ctl.expectOne(`${BASE}/precios-sucursal`);
    expect(post.request.method).toBe('POST');
    expect(post.request.body).toEqual({
      conceptoId: 'conc-3',
      listaPrecioId: 'lista-9',
      importe: 95.5,
      motivo: 'competencia local',
    });
    expect(post.request.headers.get('Idempotency-Key')).toBe(K);
    post.flush({});
    void api.cancelarPrecioDeSucursal('ps-7', 'capturado por error', K);
    const can = ctl.expectOne(`${BASE}/precios-sucursal/ps-7/cancelar`);
    expect(can.request.body).toEqual({ motivo: 'capturado por error' });
    expect(can.request.headers.get('Idempotency-Key')).toBe(K);
    can.flush({});
  });

  it('IT-600: el 409 syn.dato.lo_administra_el_central de la política se explica en español', async () => {
    const r = api.fijarPoliticaDeSucursal({ listaPrecioId: 'lista-9', variacionMinPct: -5 }, K);
    ctl
      .expectOne(`${BASE}/politicas-precio-sucursal`)
      .flush({ codigo: 'syn.dato.lo_administra_el_central' }, { status: 409, statusText: 'x' });
    const v = await r;
    expect(v.ok).toBe(false);
    if (!v.ok) expect(v.error.mensaje).toContain('oficina central');
  });
});
