import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { ControlServicio } from './control.servicio';

const BASE = '/api/v1/core';
const RARO = 'a/b?c#d e';
const CODIFICADO = 'a%2Fb%3Fc%23d%20e';

describe('ControlServicio: los segmentos de la ruta se codifican (IT-020, SPEC-CORE-002 §5.1)', () => {
  function preparar() {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    return { api: TestBed.inject(ControlServicio), ctl: TestBed.inject(HttpTestingController) };
  }
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('catálogos: nombre e id', async () => {
    const { api, ctl } = preparar();
    void api.listarCatalogo(RARO as never, { pagina: 1, tamano: 50 });
    ctl.expectOne((r) => r.url === `${BASE}/catalogos/${CODIFICADO}`).flush({});
    void api.crearElementoDeCatalogo(RARO as never, {} as never, 'k');
    ctl.expectOne(`${BASE}/catalogos/${CODIFICADO}`).flush({});
    void api.editarElementoDeCatalogo(RARO as never, RARO, {} as never, 'k');
    ctl.expectOne(`${BASE}/catalogos/${CODIFICADO}/${CODIFICADO}`).flush({});
  });

  it('series: id', async () => {
    const { api, ctl } = preparar();
    void api.editarSerie(RARO, {} as never, 'k');
    ctl.expectOne(`${BASE}/series/${CODIFICADO}`).flush({});
  });
});
