import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { CrmServicio } from './crm.servicio';
import { PendientesCrmServicio } from './pendientes.servicio';

const BASE = '/api/v1/crm';
const K = 'clave-1';

/** Rutas y cuerpos de SPEC-CRM-001 §6.1, punto 5, con literales copiados de la especificación. */
describe('CrmServicio (IT-061; SPEC-CRM-001 §6.1, punto 5)', () => {
  let api: CrmServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(CrmServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('ruta 1: POST /interacciones con su clave y el cuerpo exacto, sin empresa ni sucursal', () => {
    void api.registrarInteraccion(
      {
        terceroId: 't-1',
        tipo: 'llamada',
        resumen: 'Pidió precio',
        relacionado: { tipo: 'cotizacion', id: 'c-9' },
        tarea: { asunto: 'Llamar', fechaCompromiso: '2026-12-10' },
      },
      K,
    );
    const r = ctl.expectOne(`${BASE}/interacciones`);
    expect(r.request.method).toBe('POST');
    expect(r.request.headers.get('Idempotency-Key')).toBe(K);
    expect(r.request.body).toEqual({
      terceroId: 't-1',
      tipo: 'llamada',
      resumen: 'Pidió precio',
      relacionado: { tipo: 'cotizacion', id: 'c-9' },
      tarea: { asunto: 'Llamar', fechaCompromiso: '2026-12-10' },
    });
    expect(JSON.stringify(r.request.body)).not.toMatch(/empresaId|sucursalId/);
    r.flush({});
  });

  it('ruta 2: GET /interacciones con terceroId y paginación; ruta 5: filtros de tareas', () => {
    void api.listarInteracciones({ terceroId: 't-1', pagina: 2, tamano: 20 });
    const i = ctl.expectOne((r) => r.url === `${BASE}/interacciones`);
    expect(i.request.params.get('terceroId')).toBe('t-1');
    expect(i.request.params.get('pagina')).toBe('2');
    expect(i.request.params.get('tamano')).toBe('20');
    i.flush({});
    void api.listarTareas({
      pagina: 1,
      tamano: 50,
      alcance: 'equipo',
      sinResponsable: true,
      estado: 'abierta',
      vencimiento: 'vencida',
    });
    const t = ctl.expectOne((r) => r.url === `${BASE}/tareas`);
    expect(t.request.params.get('alcance')).toBe('equipo');
    expect(t.request.params.get('sinResponsable')).toBe('true');
    expect(t.request.params.get('estado')).toBe('abierta');
    expect(t.request.params.get('vencimiento')).toBe('vencida');
    expect(t.request.params.has('responsableId')).toBe(false);
    t.flush({});
  });

  it('rutas 4, 7, 8 y 9: cuerpos de crear, corregir, reasignar y cerrar, todos con clave', () => {
    void api.crearTarea({ terceroId: 't-1', asunto: 'A', fechaCompromiso: '2026-12-10' }, K);
    const c = ctl.expectOne(`${BASE}/tareas`);
    expect(c.request.method).toBe('POST');
    expect(c.request.body).toEqual({
      terceroId: 't-1',
      asunto: 'A',
      fechaCompromiso: '2026-12-10',
    });
    expect(c.request.headers.get('Idempotency-Key')).toBe(K);
    void api.corregirTarea('x/1', { asunto: 'B', version: 3 }, K);
    const p = ctl.expectOne(`${BASE}/tareas/x%2F1`);
    expect(p.request.method).toBe('PUT');
    expect(p.request.body).toEqual({ asunto: 'B', version: 3 });
    expect(p.request.headers.get('Idempotency-Key')).toBe(K);
    void api.reasignarTarea('x1', { responsableId: 'u-2', version: 3 }, K);
    const r = ctl.expectOne(`${BASE}/tareas/x1/reasignar`);
    expect(r.request.body).toEqual({ responsableId: 'u-2', version: 3 });
    void api.cerrarTarea('x1', { resultado: 'Compró', version: 3 }, K);
    const z = ctl.expectOne(`${BASE}/tareas/x1/cerrar`);
    expect(z.request.body).toEqual({ resultado: 'Compró', version: 3 });
    expect(z.request.headers.get('Idempotency-Key')).toBe(K);
    c.flush({});
    p.flush({});
    r.flush({});
    z.flush({});
  });

  it('rutas 10 a 13: responsables, pendientes, seguimiento e indicadores', () => {
    void api.listarResponsables({ q: 'an', pagina: 1, tamano: 20 });
    const a = ctl.expectOne((r) => r.url === `${BASE}/responsables`);
    expect(a.request.params.get('q')).toBe('an');
    a.flush({});
    void api.obtenerPendientes();
    ctl.expectOne(`${BASE}/pendientes`).flush({});
    void api.obtenerSeguimiento({ pagina: 1, tamano: 50, tipo: 'cotizacion', vista: 'porVencer' });
    const s = ctl.expectOne((r) => r.url === `${BASE}/seguimiento`);
    expect(s.request.params.get('tipo')).toBe('cotizacion');
    expect(s.request.params.get('vista')).toBe('porVencer');
    s.flush({});
    void api.obtenerIndicadores('2026-12-01', '2026-12-31');
    const i = ctl.expectOne((r) => r.url === `${BASE}/indicadores`);
    expect(i.request.params.get('desde')).toBe('2026-12-01');
    expect(i.request.params.get('hasta')).toBe('2026-12-31');
    i.flush({});
  });

  it('403 core.modulo.deshabilitado: el texto es «El seguimiento no está habilitado.»', async () => {
    const p = api.obtenerPendientes();
    ctl
      .expectOne(`${BASE}/pendientes`)
      .flush({ codigo: 'core.modulo.deshabilitado' }, { status: 403, statusText: 'Forbidden' });
    const r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) expect(r.error.mensaje).toBe('El seguimiento no está habilitado.');
  });

  it('409 crm.tarea.transicion_invalida y 422 crm.tarea.resultado_requerido usan el texto de CRM', async () => {
    const a = api.cerrarTarea('x1', { resultado: 'x', version: 1 }, K);
    ctl
      .expectOne(`${BASE}/tareas/x1/cerrar`)
      .flush({ codigo: 'crm.tarea.transicion_invalida' }, { status: 409, statusText: 'Conflict' });
    const ra = await a;
    if (!ra.ok) expect(ra.error.mensaje).toBe('La tarea ya está cerrada.');
    const b = api.cerrarTarea('x1', { resultado: '', version: 1 }, K);
    ctl
      .expectOne(`${BASE}/tareas/x1/cerrar`)
      .flush({ codigo: 'crm.tarea.resultado_requerido' }, { status: 422, statusText: 'x' });
    const rb = await b;
    if (!rb.ok) expect(rb.error.mensaje).toBe('Escriba el resultado para cerrar la tarea.');
  });

  // ---- IT-432: prospectos y oportunidades (SPEC-CRM-002 §5; literales del servidor) ----

  it('prospectos: POST con clave y cuerpo exacto; GET con paginación y convertido', () => {
    void api.crearProspecto(
      { nombre: 'Prueba Uno', telefono: '5550000001', origen: 'mostrador' },
      K,
    );
    const c = ctl.expectOne(`${BASE}/prospectos`);
    expect(c.request.method).toBe('POST');
    expect(c.request.headers.get('Idempotency-Key')).toBe(K);
    expect(c.request.body).toEqual({
      nombre: 'Prueba Uno',
      telefono: '5550000001',
      origen: 'mostrador',
    });
    c.flush({});
    void api.listarProspectos({ pagina: 2, tamano: 50, convertido: false });
    const l = ctl.expectOne(`${BASE}/prospectos?pagina=2&tamano=50&convertido=false`);
    expect(l.request.method).toBe('GET');
    l.flush({});
  });

  it('prospectos: PUT /{id} lleva solo lo que cambió y version; null vacía', () => {
    void api.corregirProspecto('t-1', { interes: null, version: 3 }, K);
    const r = ctl.expectOne(`${BASE}/prospectos/t-1`);
    expect(r.request.method).toBe('PUT');
    expect(r.request.body).toEqual({ interes: null, version: 3 });
    r.flush({});
  });

  it('prospectos: POST /{id}/convertir con su clave', () => {
    void api.convertirProspecto('t-1', K);
    const r = ctl.expectOne(`${BASE}/prospectos/t-1/convertir`);
    expect(r.request.method).toBe('POST');
    expect(r.request.headers.get('Idempotency-Key')).toBe(K);
    r.flush({});
  });

  it('oportunidades: GET lista y ficha; avanzar, ganar y perder con cuerpo exacto y clave', () => {
    void api.listarOportunidades({ pagina: 1, tamano: 50, estado: 'abierta', etapaId: 'e-1' });
    ctl.expectOne(`${BASE}/oportunidades?pagina=1&tamano=50&estado=abierta&etapaId=e-1`).flush({});
    void api.obtenerOportunidad('o-1');
    ctl.expectOne(`${BASE}/oportunidades/o-1`).flush({});
    void api.avanzarOportunidad('o-1', { etapaId: 'e-2', probabilidad: 60, version: 4 }, K);
    const a = ctl.expectOne(`${BASE}/oportunidades/o-1/avanzar`);
    expect(a.request.method).toBe('POST');
    expect(a.request.body).toEqual({ etapaId: 'e-2', probabilidad: 60, version: 4 });
    expect(a.request.headers.get('Idempotency-Key')).toBe(K);
    a.flush({});
    void api.ganarOportunidad('o-1', { version: 5 }, K);
    const g = ctl.expectOne(`${BASE}/oportunidades/o-1/ganar`);
    expect(g.request.body).toEqual({ version: 5 });
    g.flush({});
    void api.perderOportunidad('o-1', { motivoId: 'm-1', version: 5 }, K);
    const p = ctl.expectOne(`${BASE}/oportunidades/o-1/perder`);
    expect(p.request.body).toEqual({ motivoId: 'm-1', version: 5 });
    p.flush({});
  });

  it('AC-434-08: oportunidades POST y PUT con cuerpo exacto y clave; ganar con relacionado', () => {
    const alta = { terceroId: 't-1', titulo: 'Pedido', montoEstimado: 10.5, moneda: 'MXN' };
    void api.crearOportunidad(alta, K);
    const c = ctl.expectOne(`${BASE}/oportunidades`);
    expect(c.request.method).toBe('POST');
    expect(c.request.body).toEqual(alta);
    expect(c.request.headers.get('Idempotency-Key')).toBe(K);
    c.flush({});
    void api.corregirOportunidad('o-1', { titulo: 'Otro', fechaEsperada: null, version: 4 }, K);
    const p = ctl.expectOne(`${BASE}/oportunidades/o-1`);
    expect(p.request.method).toBe('PUT');
    expect(p.request.body).toEqual({ titulo: 'Otro', fechaEsperada: null, version: 4 });
    expect(p.request.headers.get('Idempotency-Key')).toBe(K);
    p.flush({});
    void api.ganarOportunidad(
      'o-1',
      { relacionado: { tipo: 'ven.cotizacion', id: 'c-1' }, version: 5 },
      K,
    );
    const g = ctl.expectOne(`${BASE}/oportunidades/o-1/ganar`);
    expect(g.request.body).toEqual({
      relacionado: { tipo: 'ven.cotizacion', id: 'c-1' },
      version: 5,
    });
    g.flush({});
  });

  it('etapas y motivos: solo activas; motivos del tipo crm.oportunidad.perdida', async () => {
    void api.listarEtapas();
    ctl.expectOne(`${BASE}/etapas?pagina=1&tamano=100&activa=true`).flush({});
    const m = api.listarMotivosDePerdida();
    ctl
      .expectOne(
        '/api/v1/core/catalogos/motivos?pagina=1&tamano=200&activo=true&tipo=crm.oportunidad.perdida',
      )
      .flush({
        datos: [
          { id: 'm-1', clave: 'precio', descripcion: 'Precio', tipo: 'crm.oportunidad.perdida' },
          { id: 'm-2', clave: 'otro', descripcion: 'Otro', tipo: 'ven.cotizacion.perdida' },
        ],
        pagina: 1,
        tamano: 200,
        total: 2,
      });
    const r = await m;
    expect(r.ok && r.valor.map((x) => x.id)).toEqual(['m-1']);
  });

  it('IT-439: embudo, etapas e indicadores con N, con sus literales (AC-CRM-06, CP-CRM-304)', async () => {
    void api.obtenerEmbudo();
    ctl.expectOne(`${BASE}/embudo`).flush({});
    void api.listarTodasLasEtapas();
    ctl.expectOne(`${BASE}/etapas?pagina=1&tamano=100`).flush({});
    void api.obtenerIndicadores('2026-12-01', '2026-12-31', { dias: 45, pagina: 2, tamano: 50 });
    ctl
      .expectOne(
        `${BASE}/indicadores?desde=2026-12-01&hasta=2026-12-31&diasSinCompra=45&pagina=2&tamano=50`,
      )
      .flush({});
    void api.crearEtapa({ nombre: 'Cotizada', orden: 2, probabilidadBase: 40, tipo: 'abierta' }, K);
    const c = ctl.expectOne(`${BASE}/etapas`);
    expect(c.request.method).toBe('POST');
    expect(c.request.headers.get('Idempotency-Key')).toBe(K);
    expect(c.request.body).toEqual({
      nombre: 'Cotizada',
      orden: 2,
      probabilidadBase: 40,
      tipo: 'abierta',
    });
    c.flush({});
    void api.cambiarEtapa('e-1', { version: 3, activa: false }, K);
    const u = ctl.expectOne(`${BASE}/etapas/e-1`);
    expect(u.request.method).toBe('PUT');
    expect(u.request.headers.get('Idempotency-Key')).toBe(K);
    expect(u.request.body).toEqual({ version: 3, activa: false });
    u.flush({});
  });
});

describe('PendientesCrmServicio (IT-061; punto 10, «Avisos»)', () => {
  let ctl: HttpTestingController;
  let svc: PendientesCrmServicio;
  const resp = (v: number, h: number) => ({
    fecha: '2026-12-03',
    vencidas: v,
    paraHoy: h,
    porVencer: 0,
    primeras: [],
    documentos: [],
  });
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    ctl = TestBed.inject(HttpTestingController);
    svc = TestBed.inject(PendientesCrmServicio);
  });
  afterEach(() => {
    svc.detener();
    ctl.verify();
  });

  it('el contador es vencidas más para hoy; un error conserva el último número', async () => {
    const a = svc.refrescar();
    ctl.expectOne(`${BASE}/pendientes`).flush(resp(2, 1));
    await a;
    expect(svc.contador()).toBe(3);
    const b = svc.refrescar();
    ctl.expectOne(`${BASE}/pendientes`).flush({}, { status: 500, statusText: 'x' });
    await b;
    expect(svc.contador()).toBe(3);
  });

  it('una respuesta vieja que llega tarde no pisa la más nueva', async () => {
    const a = svc.refrescar();
    const b = svc.refrescar();
    const [primera, segunda] = ctl.match(`${BASE}/pendientes`);
    segunda.flush(resp(5, 0));
    await b;
    primera.flush(resp(1, 0));
    await a;
    expect(svc.contador()).toBe(5);
  });
});
