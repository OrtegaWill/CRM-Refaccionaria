import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { InventariosServicio } from './inventarios.servicio';

const BASE = '/api/v1/inv';
const K = 'clave-1';

/** El contrato exacto de SPEC-INV-001 §5.1 y SPEC-INV-002 §5.1 (literales propios), con el servidor simulado. */
describe('InventariosServicio: rutas y cuerpos de SPEC-INV-001 y SPEC-INV-002 §5.1 (IT-030)', () => {
  let api: InventariosServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(InventariosServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  const escritura = (url: string, metodo: string, cuerpo: unknown) => {
    const q = ctl.expectOne(url);
    expect(q.request.method).toBe(metodo);
    expect(q.request.body).toEqual(cuerpo);
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
  };

  it('almacenes y ubicaciones: filtros, alta, PUT con version', () => {
    void api.listarAlmacenes({ pagina: 1, tamano: 200, activo: true, tipo: 'noVendible' });
    const l = ctl.expectOne((r) => r.url === `${BASE}/almacenes`);
    expect(l.request.params.get('activo')).toBe('true');
    expect(l.request.params.get('tipo')).toBe('noVendible');
    expect(l.request.params.get('tamano')).toBe('200');
    l.flush({});
    void api.crearAlmacen({ clave: 'A1', nombre: 'Uno', tipo: 'vendible' }, K);
    escritura(`${BASE}/almacenes`, 'POST', { clave: 'A1', nombre: 'Uno', tipo: 'vendible' });
    void api.editarAlmacen('a1', { activo: false, version: 3 }, K);
    escritura(`${BASE}/almacenes/a1`, 'PUT', { activo: false, version: 3 });
    void api.listarUbicaciones({ pagina: 1, tamano: 50, almacenId: 'a1', padreId: 'u0' });
    const u = ctl.expectOne((r) => r.url === `${BASE}/ubicaciones`);
    expect(u.request.params.get('almacenId')).toBe('a1');
    expect(u.request.params.get('padreId')).toBe('u0');
    u.flush({});
    void api.crearUbicacion({ almacenId: 'a1', nivel: 'zona', clave: 'Z1', nombre: 'Zona 1' }, K);
    escritura(`${BASE}/ubicaciones`, 'POST', {
      almacenId: 'a1',
      nivel: 'zona',
      clave: 'Z1',
      nombre: 'Zona 1',
    });
    void api.editarUbicacion('u1', { nombre: 'Otra', version: 1 }, K);
    escritura(`${BASE}/ubicaciones/u1`, 'PUT', { nombre: 'Otra', version: 1 });
  });

  it('saldos y kardex: conceptoId y almacenId obligatorios en el kardex, sin empresa ni sucursal', () => {
    void api.listarSaldos({
      pagina: 2,
      tamano: 50,
      almacenId: 'a1',
      q: 'x',
      soloConExistencia: true,
    });
    const s = ctl.expectOne((r) => r.url === `${BASE}/saldos`);
    expect(s.request.params.get('almacenId')).toBe('a1');
    expect(s.request.params.get('soloConExistencia')).toBe('true');
    expect(s.request.params.has('empresaId')).toBe(false);
    expect(s.request.params.has('sucursalId')).toBe(false);
    s.flush({});
    void api.listarMovimientos({
      pagina: 1,
      tamano: 50,
      conceptoId: 'c1',
      almacenId: 'a1',
      desde: '2026-01-01',
      orden: '-creadoEn',
    });
    const k = ctl.expectOne((r) => r.url === `${BASE}/movimientos`);
    expect(k.request.params.get('conceptoId')).toBe('c1');
    expect(k.request.params.get('almacenId')).toBe('a1');
    expect(k.request.params.get('orden')).toBe('-creadoEn');
    k.flush({});
  });

  it('movimiento manual: POST sin existencia ni reservado, con motivoId y clave', () => {
    void api.registrarMovimiento(
      { tipo: 'salida_merma', conceptoId: 'c1', almacenId: 'a1', cantidad: 2, motivoId: 'm1' },
      K,
    );
    escritura(`${BASE}/movimientos`, 'POST', {
      tipo: 'salida_merma',
      conceptoId: 'c1',
      almacenId: 'a1',
      cantidad: 2,
      motivoId: 'm1',
    });
  });

  it('apertura: multiparte con archivo, almacenId y simular como texto', () => {
    const archivo = new File(['codigo,cantidad\nX,1'], 'plantilla.csv', { type: 'text/csv' });
    void api.cargarApertura(archivo, 'a1', true, K);
    const q = ctl.expectOne(`${BASE}/aperturas`);
    const f = q.request.body as FormData;
    expect(f.get('almacenId')).toBe('a1');
    expect(f.get('simular')).toBe('true');
    expect(f.has('huella')).toBe(false);
    expect((f.get('archivo') as File).name).toBe('plantilla.csv');
    expect(q.request.headers.get('Idempotency-Key')).toBe(K);
    q.flush({});
    void api.cargarApertura(archivo, 'a1', false, K, 'h1');
    const r = ctl.expectOne(`${BASE}/aperturas`);
    expect((r.request.body as FormData).get('simular')).toBe('false');
    expect((r.request.body as FormData).get('huella')).toBe('h1');
    r.flush({});
  });

  it('apertura: la plantilla es del servidor', () => {
    void api.descargarPlantillaDeApertura();
    const q = ctl.expectOne(`${BASE}/aperturas/plantilla`);
    expect(q.request.method).toBe('GET');
    expect(q.request.responseType).toBe('blob');
    q.flush(new Blob(['codigo']));
  });

  it('reservas: filtros, liberar con motivo y version; negativos y valuación con fecha', () => {
    void api.listarReservas({ pagina: 1, tamano: 50, estado: 'activa', vencidas: true });
    const r = ctl.expectOne((x) => x.url === `${BASE}/reservas`);
    expect(r.request.params.get('estado')).toBe('activa');
    expect(r.request.params.get('vencidas')).toBe('true');
    r.flush({});
    void api.liberarReserva('r1', 'cancelada', 4, K);
    escritura(`${BASE}/reservas/r1/liberar`, 'POST', { motivo: 'cancelada', version: 4 });
    void api.listarNegativos({ pagina: 1, tamano: 50, estado: 'pendiente' });
    const n = ctl.expectOne((x) => x.url === `${BASE}/negativos`);
    expect(n.request.params.get('estado')).toBe('pendiente');
    n.flush({});
    void api.obtenerValuacion({ pagina: 1, tamano: 50, fecha: '2026-12-01', almacenId: 'a1' });
    const v = ctl.expectOne((x) => x.url === `${BASE}/valuacion`);
    expect(v.request.params.get('fecha')).toBe('2026-12-01');
    expect(v.request.params.get('almacenId')).toBe('a1');
    v.flush({});
  });

  it('conteos: abrir, capturar, cerrar, autorizar y cancelar con su cuerpo y version', () => {
    void api.abrirConteo({ almacenId: 'a1', tipo: 'ciclico', conceptoIds: ['c1'] }, K);
    escritura(`${BASE}/conteos`, 'POST', { almacenId: 'a1', tipo: 'ciclico', conceptoIds: ['c1'] });
    void api.obtenerConteo('t1', { pagina: 2, tamano: 100, q: 'abc' });
    const g = ctl.expectOne((x) => x.url === `${BASE}/conteos/t1`);
    expect(g.request.params.get('pagina')).toBe('2');
    expect(g.request.params.get('q')).toBe('abc');
    g.flush({});
    void api.capturarConteo('t1', [{ conceptoId: 'c1', cantidad: 0 }], 2, K);
    escritura(`${BASE}/conteos/t1/capturar`, 'POST', {
      lineas: [{ conceptoId: 'c1', cantidad: 0 }],
      version: 2,
    });
    void api.cerrarConteo('t1', 3, K);
    escritura(`${BASE}/conteos/t1/cerrar`, 'POST', { version: 3 });
    void api.autorizarConteo('t1', { lineaIds: ['l1'], motivo: 'ok', version: 4 }, K);
    escritura(`${BASE}/conteos/t1/autorizar`, 'POST', {
      lineaIds: ['l1'],
      motivo: 'ok',
      version: 4,
    });
    void api.cancelarConteo('t1', 'abandonado', 4, K);
    escritura(`${BASE}/conteos/t1/cancelar`, 'POST', { motivo: 'abandonado', version: 4 });
  });

  it('ajustes: solicitar, autorizar, rechazar', () => {
    void api.solicitarAjuste(
      {
        clase: 'merma',
        almacenId: 'a1',
        motivoId: 'm1',
        lineas: [{ conceptoId: 'c1', sentido: -1, cantidad: 1 }],
      },
      K,
    );
    escritura(`${BASE}/ajustes`, 'POST', {
      clase: 'merma',
      almacenId: 'a1',
      motivoId: 'm1',
      lineas: [{ conceptoId: 'c1', sentido: -1, cantidad: 1 }],
    });
    void api.autorizarAjuste('j1', 2, K);
    escritura(`${BASE}/ajustes/j1/autorizar`, 'POST', { version: 2 });
    void api.rechazarAjuste('j1', 'no procede', 2, K);
    escritura(`${BASE}/ajustes/j1/rechazar`, 'POST', { motivo: 'no procede', version: 2 });
  });

  it('traspasos: los siete pasos con su cuerpo', () => {
    void api.solicitarTraspaso(
      {
        almacenOrigenId: 'a1',
        almacenDestinoId: 'a2',
        lineas: [{ conceptoId: 'c1', cantidad: 3 }],
      },
      K,
    );
    escritura(`${BASE}/traspasos`, 'POST', {
      almacenOrigenId: 'a1',
      almacenDestinoId: 'a2',
      lineas: [{ conceptoId: 'c1', cantidad: 3 }],
    });
    void api.autorizarTraspaso('p1', 1, K);
    escritura(`${BASE}/traspasos/p1/autorizar`, 'POST', { version: 1 });
    void api.rechazarTraspaso('p1', 'no', 1, K);
    escritura(`${BASE}/traspasos/p1/rechazar`, 'POST', { motivo: 'no', version: 1 });
    void api.enviarTraspaso('p1', { lineas: [{ lineaId: 'l1', cantidad: 2 }], version: 2 }, K);
    escritura(`${BASE}/traspasos/p1/enviar`, 'POST', {
      lineas: [{ lineaId: 'l1', cantidad: 2 }],
      version: 2,
    });
    void api.recibirTraspaso(
      'p1',
      { lineas: [{ lineaId: 'l1', cantidadRecibida: 1, cantidadDanada: 1 }], version: 3 },
      K,
    );
    escritura(`${BASE}/traspasos/p1/recibir`, 'POST', {
      lineas: [{ lineaId: 'l1', cantidadRecibida: 1, cantidadDanada: 1 }],
      version: 3,
    });
    void api.cerrarTraspaso('p1', 4, K, 'faltó una pieza');
    escritura(`${BASE}/traspasos/p1/cerrar`, 'POST', { motivo: 'faltó una pieza', version: 4 });
    void api.cerrarTraspaso('p1', 4, K);
    escritura(`${BASE}/traspasos/p1/cerrar`, 'POST', { version: 4 });
  });

  it('mínimos y máximos: PUT con null explícito; resurtido y sin movimiento con dias', () => {
    void api.listarProductosAlmacen({ pagina: 1, tamano: 50, almacenId: 'a1', q: 'x' });
    ctl.expectOne((x) => x.url === `${BASE}/productos-almacen`).flush({});
    void api.guardarProductoAlmacen(
      { conceptoId: 'c1', almacenId: 'a1', minimo: 2, maximo: null, version: 5 },
      K,
    );
    escritura(`${BASE}/productos-almacen`, 'PUT', {
      conceptoId: 'c1',
      almacenId: 'a1',
      minimo: 2,
      maximo: null,
      version: 5,
    });
    void api.listarResurtido({ pagina: 1, tamano: 50, almacenId: 'a1' });
    ctl.expectOne((x) => x.url === `${BASE}/resurtido`).flush({});
    void api.listarSinMovimiento({ pagina: 1, tamano: 50, dias: 90 });
    const q = ctl.expectOne((x) => x.url === `${BASE}/sin-movimiento`);
    expect(q.request.params.get('dias')).toBe('90');
    q.flush({});
  });

  it('la regla dura 5: el servicio no ofrece editar ni borrar movimientos, saldos ni reservas', () => {
    const metodos = Object.getOwnPropertyNames(InventariosServicio.prototype);
    expect(
      metodos.filter((m) => /borrar|eliminar|editarMovimiento|editarSaldo|editarReserva/i.test(m)),
    ).toEqual([]);
  });

  it('un código del módulo se explica con su texto', async () => {
    const p = api.liberarReserva('r1', 'x', 1, K);
    ctl
      .expectOne(`${BASE}/reservas/r1/liberar`)
      .flush({ codigo: 'inv.reserva.transicion_invalida' }, { status: 409, statusText: 'x' });
    const r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) expect(r.error.mensaje).toContain('ya fue consumida o liberada');
  });

  it('CP-INV-89, verificación de saldos: la última, verificar sin cuerpo y recalcular sin cantidades', () => {
    void api.ultimaVerificacion();
    const g = ctl.expectOne(`${BASE}/verificaciones/ultima`);
    expect(g.request.method).toBe('GET');
    g.flush({});
    void api.verificarSaldos(K);
    escritura(`${BASE}/verificaciones`, 'POST', null);
    void api.recalcularSaldos([{ conceptoId: 'c-1', almacenId: 'al-1' }], 'prueba', K);
    escritura(`${BASE}/verificaciones/recalcular`, 'POST', {
      lineas: [{ conceptoId: 'c-1', almacenId: 'al-1' }],
      motivo: 'prueba',
    });
  });
});
