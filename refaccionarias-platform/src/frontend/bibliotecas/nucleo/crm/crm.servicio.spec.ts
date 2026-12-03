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
