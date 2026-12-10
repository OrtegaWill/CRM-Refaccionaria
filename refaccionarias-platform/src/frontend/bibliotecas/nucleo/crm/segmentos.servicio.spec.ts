import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { CrmServicio } from './crm.servicio';

const BASE = '/api/v1/crm';
const K = 'clave-seg-1';
const ID = '0190d6a2-0000-7000-8000-000000000001';

/** Rutas y cuerpos de `RutasDeCrm` «/segmentos» (US-CRM-012), con literales propios copiados del servidor. */
describe('CrmServicio · segmentos (US-CRM-012; SPEC-CRM-002 §6 punto 6)', () => {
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

  it('CP-SEG-01: GET /segmentos con pagina y tamano, sin empresa ni sucursal', () => {
    void api.listarSegmentos({ pagina: 2, tamano: 50 });
    const r = ctl.expectOne((q) => q.url === `${BASE}/segmentos`);
    expect(r.request.method).toBe('GET');
    expect(r.request.params.get('pagina')).toBe('2');
    expect(r.request.params.get('tamano')).toBe('50');
    expect(r.request.params.has('empresaId')).toBe(false);
    expect(r.request.params.has('sucursalId')).toBe(false);
    r.flush({ datos: [], pagina: 2, tamano: 50, total: 0 });
  });

  it('CP-SEG-02: POST /segmentos con la clave y el cuerpo exacto', () => {
    void api.crearSegmento(
      {
        nombre: 'Flotilleros',
        criterios: {
          version: 1,
          clasificaciones: ['c-1'],
          roles: ['cliente'],
          conUnidades: true,
          compras: { desde: '2026-01-01', hasta: '2026-06-30' },
        },
      },
      K,
    );
    const r = ctl.expectOne(`${BASE}/segmentos`);
    expect(r.request.method).toBe('POST');
    expect(r.request.headers.get('Idempotency-Key')).toBe(K);
    expect(r.request.body).toEqual({
      nombre: 'Flotilleros',
      criterios: {
        version: 1,
        clasificaciones: ['c-1'],
        roles: ['cliente'],
        conUnidades: true,
        compras: { desde: '2026-01-01', hasta: '2026-06-30' },
      },
    });
    r.flush({});
  });

  it('CP-SEG-03: PUT /segmentos/{id} manda solo lo cambiado y la versión, sin vaciar lo demás', () => {
    void api.cambiarSegmento(ID, { nombre: 'Flotilleros norte', version: 3 }, K);
    const r = ctl.expectOne(`${BASE}/segmentos/${ID}`);
    expect(r.request.method).toBe('PUT');
    expect(r.request.headers.get('Idempotency-Key')).toBe(K);
    expect(r.request.body).toEqual({ nombre: 'Flotilleros norte', version: 3 });
    r.flush({});
  });

  it('CP-SEG-04: GET /segmentos/{id}/terceros con diasSinCompra entero y paginación', () => {
    void api.listarTercerosDeSegmento(ID, { pagina: 1, tamano: 50, diasSinCompra: 90 });
    const r = ctl.expectOne((q) => q.url === `${BASE}/segmentos/${ID}/terceros`);
    expect(r.request.method).toBe('GET');
    expect(r.request.params.get('diasSinCompra')).toBe('90');
    expect(r.request.params.get('pagina')).toBe('1');
    expect(r.request.params.get('tamano')).toBe('50');
    r.flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
  });

  it('CP-SEG-05: sin diasSinCompra no se manda el parámetro', () => {
    void api.listarTercerosDeSegmento(ID, { pagina: 1, tamano: 50 });
    const r = ctl.expectOne((q) => q.url === `${BASE}/segmentos/${ID}/terceros`);
    expect(r.request.params.has('diasSinCompra')).toBe(false);
    r.flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
  });
});
