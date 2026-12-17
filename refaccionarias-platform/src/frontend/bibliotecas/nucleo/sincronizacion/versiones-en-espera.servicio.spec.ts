import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import {
  VersionesEnEsperaServicio,
  type VersionConfirmada,
  type VersionRechazada,
  type VersionesEnEspera,
} from './versiones-en-espera.servicio';

// Literales propios del contrato de IT-704 (L4): no se usan las constantes del código.
const BASE = '/api/v1/syn/versiones';

const CONTRATO_EN_ESPERA = {
  umbralPct: 10,
  elementos: [
    {
      ambito: 'empresa',
      numero: 7,
      proporcionPct: 12.5,
      preciosQueCambian: 25,
      preciosComparados: 200,
      enEsperaDesde: '2026-12-15T16:30:00Z',
    },
  ],
} satisfies VersionesEnEspera;

const CONTRATO_CONFIRMADA = {
  ambito: 'empresa',
  numero: 7,
  estado: 'activa',
} satisfies VersionConfirmada;

const CONTRATO_RECHAZADA = {
  ambito: 'automotriz',
  numero: 3,
  estado: 'rechazada',
  motivo: 'Precios de prueba',
} satisfies VersionRechazada;

describe('VersionesEnEsperaServicio (IT-709; contrato de IT-704)', () => {
  function preparar() {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    return {
      api: TestBed.inject(VersionesEnEsperaServicio),
      ctl: TestBed.inject(HttpTestingController),
    };
  }
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('consultar: GET /syn/versiones/en-espera, sin cuerpo ni clave', async () => {
    const { api, ctl } = preparar();
    const p = api.consultar();
    const q = ctl.expectOne(`${BASE}/en-espera`);
    expect(q.request.method).toBe('GET');
    q.flush(CONTRATO_EN_ESPERA);
    const r = await p;
    expect(r.ok && r.valor.elementos[0].proporcionPct).toBe(12.5);
  });

  it('confirmar: POST …/{ambito}/{numero}/confirmar con cuerpo {} e Idempotency-Key', async () => {
    const { api, ctl } = preparar();
    const p = api.confirmar('empresa', 7, 'clave-de-prueba-1');
    const q = ctl.expectOne(`${BASE}/empresa/7/confirmar`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({});
    expect(q.request.headers.get('Idempotency-Key')).toBe('clave-de-prueba-1');
    q.flush(CONTRATO_CONFIRMADA);
    expect((await p).ok).toBe(true);
  });

  it('rechazar: POST …/{ambito}/{numero}/rechazar con cuerpo { motivo } exacto e Idempotency-Key', async () => {
    const { api, ctl } = preparar();
    const p = api.rechazar('automotriz', 3, 'Precios de prueba', 'clave-de-prueba-2');
    const q = ctl.expectOne(`${BASE}/automotriz/3/rechazar`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ motivo: 'Precios de prueba' });
    expect(q.request.headers.get('Idempotency-Key')).toBe('clave-de-prueba-2');
    q.flush(CONTRATO_RECHAZADA);
    expect((await p).ok).toBe(true);
  });

  it('409 syn.version.transicion_invalida: conflicto con su texto, sin reintento', async () => {
    const { api, ctl } = preparar();
    const p = api.confirmar('empresa', 7, 'clave-de-prueba-3');
    ctl
      .expectOne(`${BASE}/empresa/7/confirmar`)
      .flush({ codigo: 'syn.version.transicion_invalida' }, { status: 409, statusText: 'x' });
    const r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) {
      expect(r.error.clase).toBe('conflicto');
      expect(r.error.mensaje).toContain('Ya no está en espera');
    }
    ctl.expectNone(`${BASE}/empresa/7/confirmar`);
  });

  it('403, 404 y 422 se traducen por su clase', async () => {
    const { api, ctl } = preparar();
    const casos: [number, string, string][] = [
      [403, 'core.permiso.denegado', 'permiso'],
      [404, 'core.no_existe', 'no-existe'],
      [422, 'syn.datos_invalidos', 'regla'],
    ];
    for (const [estado, codigo, clase] of casos) {
      const p = api.rechazar('empresa', 7, 'x', 'clave-de-prueba-4');
      ctl
        .expectOne(`${BASE}/empresa/7/rechazar`)
        .flush({ codigo }, { status: estado, statusText: 'x' });
      const r = await p;
      expect(!r.ok && r.error.clase).toBe(clase);
    }
  });
});
