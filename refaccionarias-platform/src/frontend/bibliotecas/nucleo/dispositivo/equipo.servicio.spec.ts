import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO, Entorno } from '../configuracion/entorno';
import { ESPERA_DE_EQUIPO_MS, EquipoServicio } from './equipo.servicio';

const API = '/api/v1';
const URL = `${API}/syn/equipo`;

function preparar(banderas: Entorno['banderas'] = { pcConParDeClaves: true }) {
  TestBed.configureTestingModule({
    providers: [
      { provide: ENTORNO, useValue: { urlApi: API, banderas } },
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });
  return { equipo: TestBed.inject(EquipoServicio), ctl: TestBed.inject(HttpTestingController) };
}

const tick = () => new Promise<void>((r) => setTimeout(r, 0));

describe('EquipoServicio: GET /syn/equipo al abrir (IT-850; enmienda de SPEC-SYN-001 §5)', () => {
  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
    vi.useRealTimers();
  });

  it('criterio 1: 200 autorizado deja el equipo autorizado con su id, nombre, tipo y sucursal', async () => {
    const { equipo, ctl } = preparar();
    const p = equipo.consultar();
    expect(equipo.estado()).toBe('consultando');
    const r = ctl.expectOne(URL);
    expect(r.request.method).toBe('GET');
    expect(r.request.headers.keys()).toEqual([]);
    r.flush({
      autorizado: true,
      dispositivoId: 'eq-1',
      nombre: 'Caja 1',
      tipo: 'caja',
      sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
    });
    await p;
    expect(equipo.estado()).toBe('autorizado');
    expect(equipo.autorizado()).toBe(true);
    expect(equipo.motivo()).toBeNull();
    expect(equipo.dispositivoId()).toBe('eq-1');
    expect(equipo.nombre()).toBe('Caja 1');
    expect(equipo.tipo()).toBe('caja');
    expect(equipo.sucursal()).toEqual({ id: 's1', codigo: 'MAT', nombre: 'Matriz' });
    expect(equipo.bloqueado()).toBeNull();
  });

  for (const motivo of ['suspendida', 'revocada', 'no-reconocida'] as const) {
    it(`criterio 4: 200 { autorizado: false, motivo: ${motivo} } bloquea con ese motivo`, async () => {
      const { equipo, ctl } = preparar();
      const p = equipo.consultar();
      ctl.expectOne(URL).flush({ autorizado: false, motivo });
      await p;
      expect(equipo.estado()).toBe('no-autorizado');
      expect(equipo.motivo()).toBe(motivo);
      expect(equipo.bloqueado()).toBe(motivo);
      expect(equipo.dispositivoId()).toBeNull();
    });

    it(`criterio 4: 403 core.sesion.dispositivo_no_autorizado con motivo ${motivo} bloquea igual`, async () => {
      const { equipo, ctl } = preparar();
      const p = equipo.consultar();
      ctl
        .expectOne(URL)
        .flush(
          { codigo: 'core.sesion.dispositivo_no_autorizado', motivo },
          { status: 403, statusText: 'Forbidden' },
        );
      await p;
      expect(equipo.bloqueado()).toBe(motivo);
    });
  }

  it('criterio 5: 200 sin-certificado lo confirma el servidor: sin bloqueo y con el aviso de «PC sin identidad»', async () => {
    const { equipo, ctl } = preparar();
    const p = equipo.consultar();
    ctl.expectOne(URL).flush({ autorizado: false, motivo: 'sin-certificado' });
    await p;
    expect(equipo.motivo()).toBe('sin-certificado');
    expect(equipo.bloqueado()).toBeNull();
    expect(equipo.sinCertificadoConfirmado()).toBe(true);
    expect(equipo.autorizado()).toBe(false);
  });

  const fallos: [string, (ctl: HttpTestingController) => void][] = [
    ['sin red', (c) => c.expectOne(URL).error(new ProgressEvent('error'), { status: 0 })],
    ['404', (c) => c.expectOne(URL).flush(null, { status: 404, statusText: 'Not Found' })],
    ['500', (c) => c.expectOne(URL).flush(null, { status: 500, statusText: 'Error' })],
    [
      '403 sin motivo',
      (c) =>
        c.expectOne(URL).flush({ codigo: 'otra.cosa' }, { status: 403, statusText: 'Forbidden' }),
    ],
    [
      '200 con un motivo desconocido',
      (c) => c.expectOne(URL).flush({ autorizado: false, motivo: 'x' }),
    ],
  ];
  for (const [nombre, responder] of fallos) {
    it(`criterio 7 y M4: ${nombre} cuenta como sin-certificado, sin bloqueo y sin el aviso de «PC sin identidad»`, async () => {
      const { equipo, ctl } = preparar();
      const p = equipo.consultar();
      responder(ctl);
      await p;
      expect(equipo.estado()).toBe('no-autorizado');
      expect(equipo.motivo()).toBe('sin-certificado');
      expect(equipo.bloqueado()).toBeNull();
      expect(equipo.sinCertificadoConfirmado()).toBe(false);
    });
  }

  it('criterio 7: sin respuesta en 5 s cuenta como sin-certificado (fallo)', async () => {
    vi.useFakeTimers();
    const { equipo, ctl } = preparar();
    const p = equipo.consultar();
    const r = ctl.expectOne(URL);
    await vi.advanceTimersByTimeAsync(ESPERA_DE_EQUIPO_MS - 1);
    expect(equipo.estado()).toBe('consultando');
    await vi.advanceTimersByTimeAsync(1);
    await p;
    expect(ESPERA_DE_EQUIPO_MS).toBe(5000);
    expect(equipo.motivo()).toBe('sin-certificado');
    expect(equipo.sinCertificadoConfirmado()).toBe(false);
    expect(r.cancelled).toBe(true);
  });

  it('criterio 9 y M6: con la bandera apagada no pide nada y se queda sin consultar', async () => {
    const { equipo, ctl } = preparar({});
    await equipo.consultar();
    ctl.expectNone(URL);
    expect(equipo.estado()).toBe('sin-consultar');
    expect(equipo.habilitado).toBe(false);
  });

  it('«Volver a comprobar»: una consulta nueva reemplaza a la anterior', async () => {
    const { equipo, ctl } = preparar();
    const p1 = equipo.consultar();
    ctl.expectOne(URL).flush({ autorizado: false, motivo: 'suspendida' });
    await p1;
    const p2 = equipo.consultar();
    expect(equipo.estado()).toBe('consultando');
    ctl.expectOne(URL).flush({
      autorizado: true,
      dispositivoId: 'eq-1',
      nombre: 'Caja 1',
      tipo: 'caja',
      sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
    });
    await p2;
    await tick();
    expect(equipo.autorizado()).toBe(true);
    expect(equipo.bloqueado()).toBeNull();
  });
});
