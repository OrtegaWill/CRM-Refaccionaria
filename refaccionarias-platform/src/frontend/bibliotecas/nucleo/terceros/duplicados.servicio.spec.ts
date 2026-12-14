import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { DuplicadosServicio } from './duplicados.servicio';

const BASE = '/api/v1/ter';

/** IT-637: GET /ter/terceros/{id}/duplicados (SPEC-TER-001 §5, DEC-115 punto 2). Una consulta, sin escritura. */
describe('IT-637: posibles duplicados de una ficha (SPEC-TER-001 §5)', () => {
  let api: DuplicadosServicio;
  let ctl: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    api = TestBed.inject(DuplicadosServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctl.verify());

  it('pide la lista del tercero indicado con GET y sin Idempotency-Key', () => {
    void api.listar('t-1');
    const q = ctl.expectOne(`${BASE}/terceros/t-1/duplicados`);
    expect(q.request.method).toBe('GET');
    expect(q.request.headers.has('Idempotency-Key')).toBe(false);
    expect(q.request.params.keys()).toEqual([]);
    q.flush({ coincidencias: [] });
  });

  it('codifica el id para que no cambie la ruta', () => {
    void api.listar('a/b c');
    ctl.expectOne(`${BASE}/terceros/a%2Fb%20c/duplicados`).flush({ coincidencias: [] });
  });

  it('un fallo llega como error y no lanza', async () => {
    const r = api.listar('t-1');
    ctl
      .expectOne(`${BASE}/terceros/t-1/duplicados`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'Not Found' });
    expect((await r).ok).toBe(false);
  });
});
