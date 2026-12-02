import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { AutomotrizServicio } from './automotriz.servicio';

const BASE = '/api/v1/aut';
const K = 'clave-1';

/** El contrato exacto de SPEC-AUT-001 §5.1 (literales propios), con el servidor simulado. */
describe('AutomotrizServicio: rutas y cuerpos de SPEC-AUT-001 §5.1 (IT-032)', () => {
  let api: AutomotrizServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(AutomotrizServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  const lectura = (ruta: string, esperados: Record<string, string>, ausentes: string[] = []) => {
    const q = ctl.expectOne((r) => r.url === `${BASE}/${ruta}`);
    expect(q.request.method).toBe('GET');
    for (const [k, v] of Object.entries(esperados)) expect(q.request.params.get(k)).toBe(v);
    for (const k of ausentes) expect(q.request.params.has(k)).toBe(false);
    q.flush({});
  };
  const escritura = (url: string, metodo: string, cuerpo: unknown) => {
    const q = ctl.expectOne(url);
    expect(q.request.method).toBe(metodo);
    expect(q.request.body).toEqual(cuerpo);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
  };

  it('navegación: marcas, modelos, configuraciones, tipos de parte y partes de referencia', () => {
    void api.listarMarcas({ pagina: 1, tamano: 200 });
    lectura('vehiculos/marcas', { pagina: '1', tamano: '200' }, ['q']);
    void api.listarModelos({ pagina: 1, tamano: 200, marcaId: 'm1', q: 'ab' });
    lectura('vehiculos/modelos', { marcaId: 'm1', q: 'ab' });
    void api.listarConfiguraciones({ pagina: 1, tamano: 200, modeloId: 'mo1', anio: 2020 });
    lectura('vehiculos/configuraciones', { modeloId: 'mo1', anio: '2020' }, ['region']);
    void api.listarTiposDeParte({ pagina: 1, tamano: 200, configuracionId: 'c1' });
    lectura('tipos-parte', { configuracionId: 'c1' }, ['padreId']);
    void api.listarPartesDeReferencia({ pagina: 1, tamano: 20, q: 'zz9' });
    lectura('partes-referencia', { q: 'zz9' });
  });

  it('búsqueda: manda solo lo que hay y `amplia` solo en verdadero; nunca empresa ni sucursal', () => {
    void api.buscar({ pagina: 1, tamano: 50, q: 'ddnc 9911', configuracionId: 'c1', amplia: true });
    const q = ctl.expectOne((r) => r.url === `${BASE}/busqueda`);
    expect(q.request.params.get('q')).toBe('ddnc 9911');
    expect(q.request.params.get('configuracionId')).toBe('c1');
    expect(q.request.params.get('amplia')).toBe('true');
    expect(q.request.params.has('empresaId')).toBe(false);
    expect(q.request.params.has('sucursalId')).toBe(false);
    q.flush({});
    void api.buscar({ pagina: 2, tamano: 50, q: 'x', amplia: false });
    lectura('busqueda', { pagina: '2' }, ['amplia', 'configuracionId', 'marcaId']);
  });

  it('partes por vehículo y ficha', () => {
    void api.partesDeConfiguracion('c 1', { pagina: 1, tamano: 50, tipoParteId: 't1' });
    lectura('configuraciones/c%201/partes', { tipoParteId: 't1' });
    void api.ficha('k1', { configuracionId: 'c1', aplicacionesPagina: 2, aplicacionesTamano: 20 });
    lectura('partes/k1/ficha', { configuracionId: 'c1', aplicacionesPagina: '2' }, [
      'listaPrecioId',
    ]);
  });

  it('aplicaciones: alta, PUT con version y revisar con version', () => {
    void api.listarAplicaciones({ pagina: 1, tamano: 50, conceptoId: 'k1', revisada: false });
    lectura('aplicaciones', { conceptoId: 'k1', revisada: 'false' });
    const nueva = {
      parteReferenciaId: 'p1',
      configuracionId: 'c1',
      posicion: 'delantera',
      lado: 'ambos',
      fuente: 'Fuente de prueba',
    };
    void api.crearAplicacion(nueva, K);
    escritura(`${BASE}/aplicaciones`, 'POST', nueva);
    void api.editarAplicacion('a1', { estado: 'retirada', version: 4 }, K);
    escritura(`${BASE}/aplicaciones/a1`, 'PUT', { estado: 'retirada', version: 4 });
    void api.revisarAplicacion('a1', { version: 4 }, K);
    escritura(`${BASE}/aplicaciones/a1/revisar`, 'POST', { version: 4 });
  });

  it('referencias cruzadas, vínculos y números alternos', () => {
    void api.listarReferenciasCruzadas({
      pagina: 1,
      tamano: 50,
      numero: 'ab-1',
      tipo: 'sustitucion',
    });
    lectura('referencias-cruzadas', { numero: 'ab-1', tipo: 'sustitucion' });
    const cruce = { numeroOrigen: 'A1', numeroDestino: 'B2', tipo: 'equivalente', fuente: 'F' };
    void api.crearReferenciaCruzada(
      { numeroOrigen: 'A1', numeroDestino: 'B2', tipo: 'equivalente', fuente: 'F' },
      K,
    );
    escritura(`${BASE}/referencias-cruzadas`, 'POST', cruce);
    void api.editarReferenciaCruzada('r1', { estado: 'retirada', version: 2 }, K);
    escritura(`${BASE}/referencias-cruzadas/r1`, 'PUT', { estado: 'retirada', version: 2 });
    void api.listarVinculos({ pagina: 1, tamano: 50, conceptoId: 'k1' });
    lectura('vinculos', { conceptoId: 'k1' });
    void api.crearVinculo({ conceptoId: 'k1', parteReferenciaId: 'p1', tipoOpcion: 'original' }, K);
    escritura(`${BASE}/vinculos`, 'POST', {
      conceptoId: 'k1',
      parteReferenciaId: 'p1',
      tipoOpcion: 'original',
    });
    void api.editarVinculo('v1', { activo: false, version: 1 }, K);
    escritura(`${BASE}/vinculos/v1`, 'PUT', { activo: false, version: 1 });
    void api.listarNumerosAlternos({ pagina: 1, tamano: 50, conceptoId: 'k1' });
    lectura('numeros-alternos', { conceptoId: 'k1' });
    void api.crearNumeroAlterno({ conceptoId: 'k1', numero: 'XY 12' }, K);
    escritura(`${BASE}/numeros-alternos`, 'POST', { conceptoId: 'k1', numero: 'XY 12' });
    void api.editarNumeroAlterno('n1', { activo: false, version: 3 }, K);
    escritura(`${BASE}/numeros-alternos/n1`, 'PUT', { activo: false, version: 3 });
  });

  it('versiones: carga multiparte, activar y descartar con version, y errores paginados', () => {
    void api.listarVersiones({ pagina: 1, tamano: 20, estado: 'validada' });
    lectura('versiones', { estado: 'validada' });
    void api.obtenerVersion('v 1', { pagina: 2, tamano: 100 });
    lectura('versiones/v%201', { pagina: '2', tamano: '100' });
    const archivo = new File(['x'], 'paquete.csv', { type: 'text/csv' });
    void api.cargarVersion(archivo, 4, K);
    const q = ctl.expectOne(`${BASE}/versiones`);
    expect(q.request.method).toBe('POST');
    const f = q.request.body as FormData;
    expect((f.get('archivo') as File).name).toBe('paquete.csv');
    expect(f.get('numero')).toBe('4');
    expect(f.has('simular')).toBe(false);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
    void api.activarVersion('v1', 5, K);
    escritura(`${BASE}/versiones/v1/activar`, 'POST', { version: 5 });
    void api.descartarVersion('v1', { motivo: 'Archivo equivocado', version: 5 }, K);
    escritura(`${BASE}/versiones/v1/descartar`, 'POST', {
      motivo: 'Archivo equivocado',
      version: 5,
    });
  });

  it('vehículo de la unidad: GET y PUT con version solo al actualizar', () => {
    void api.obtenerVehiculoDeUnidad('u1');
    const g = ctl.expectOne(`${BASE}/unidades/u1/vehiculo`);
    expect(g.request.method).toBe('GET');
    g.flush({});
    void api.guardarVehiculoDeUnidad('u1', { configuracionId: 'c1', placa: 'ABC123' }, K);
    escritura(`${BASE}/unidades/u1/vehiculo`, 'PUT', { configuracionId: 'c1', placa: 'ABC123' });
    void api.guardarVehiculoDeUnidad('u1', { numeroSerie: null, version: 2 }, K);
    escritura(`${BASE}/unidades/u1/vehiculo`, 'PUT', { numeroSerie: null, version: 2 });
  });

  it('un código propio de AUT se explica con su texto', async () => {
    const p = api.crearAplicacion(
      { parteReferenciaId: 'p', configuracionId: 'c', posicion: 'a', lado: 'b', fuente: 'f' },
      K,
    );
    ctl
      .expectOne(`${BASE}/aplicaciones`)
      .flush(
        { codigo: 'aut.aplicacion.repetida' },
        { status: 422, statusText: 'Unprocessable Entity' },
      );
    const r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) expect(r.error.mensaje).toContain('ya existe');
  });
});
