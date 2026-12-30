import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import {
  SaltosDeFoliosServicio,
  type SaltoDeFolios,
  type SaltosDeFolios,
} from './saltos-de-folios.servicio';

// Literales propios del contrato de IT-1324 (L4): no se usan las constantes del código. Datos ficticios.
const BASE = '/api/v1/syn/saltos-de-folios';

const CONTRATO_FIRMADO = {
  id: 'salto-1',
  estado: 'firmado',
  creadoEn: '2026-12-30T16:00:00Z',
  totalFolios: 20,
  series: [{ tipoDocumento: 'venta', desde: 101, hasta: 120 }],
  solicitadoPor: 'Supervisor de prueba',
  firmadoPor: 'Gerente de prueba',
  firmadoEn: '2026-12-30T16:10:00Z',
  usadoEn: null,
  operador: null,
} satisfies SaltoDeFolios;

const CONTRATO_LISTA = { elementos: [CONTRATO_FIRMADO] } satisfies SaltosDeFolios;

describe('SaltosDeFoliosServicio (IT-1324; SPEC-SYN-002 §8.9)', () => {
  function preparar() {
    TestBed.configureTestingModule({
      providers: [
        { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    return {
      api: TestBed.inject(SaltosDeFoliosServicio),
      ctl: TestBed.inject(HttpTestingController),
    };
  }
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('consultar: GET /syn/saltos-de-folios, sin cuerpo ni clave', async () => {
    const { api, ctl } = preparar();
    const p = api.consultar();
    const q = ctl.expectOne(BASE);
    expect(q.request.method).toBe('GET');
    expect(q.request.headers.has('Idempotency-Key')).toBe(false);
    q.flush(CONTRATO_LISTA);
    const r = await p;
    expect(r.ok && r.valor.elementos[0].series[0].hasta).toBe(120);
  });

  it('pedirFirma: POST …/{id}/firma con cuerpo { motivo } exacto e Idempotency-Key', async () => {
    const { api, ctl } = preparar();
    const p = api.pedirFirma('salto-1', 'Restauración de prueba', 'clave-de-prueba-1');
    const q = ctl.expectOne(`${BASE}/salto-1/firma`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ motivo: 'Restauración de prueba' });
    expect(q.request.headers.get('Idempotency-Key')).toBe('clave-de-prueba-1');
    q.flush(CONTRATO_FIRMADO);
    expect((await p).ok).toBe(true);
  });

  it('409 syn.salto_folios.transicion_invalida: conflicto con su texto', async () => {
    const { api, ctl } = preparar();
    const p = api.pedirFirma('salto-1', 'x', 'clave-de-prueba-2');
    ctl
      .expectOne(`${BASE}/salto-1/firma`)
      .flush({ codigo: 'syn.salto_folios.transicion_invalida' }, { status: 409, statusText: 'x' });
    const r = await p;
    expect(!r.ok && r.error.clase).toBe('conflicto');
    expect(!r.ok && r.error.mensaje).toContain('ya no está pendiente de firma');
  });
});
