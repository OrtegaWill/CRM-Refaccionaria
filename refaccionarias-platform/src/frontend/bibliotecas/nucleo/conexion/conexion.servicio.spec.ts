import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import {
  ConexionServicio,
  ESPERA_SALUD_MS,
  INTERVALO_SALUD_FALLA_MS,
  INTERVALO_SALUD_MS,
} from './conexion.servicio';

const SALUD = '/api/v1/core/salud';
const OK = { estado: 'ok', servidor: 'ok', baseDatos: 'ok' };

describe('ConexionServicio (IT-012, criterio 6; diseno-interfaz.md §8)', () => {
  let conexion: ConexionServicio;
  let ctl: HttpTestingController;
  const enLinea = (valor: boolean) => {
    vi.spyOn(window.navigator, 'onLine', 'get').mockReturnValue(valor);
    window.dispatchEvent(new Event(valor ? 'online' : 'offline'));
  };
  const respuesta = (cuerpo: object, init?: { status: number; statusText: string }) => {
    ctl.expectOne(SALUD).flush(cuerpo, init);
    return vi.advanceTimersByTimeAsync(0);
  };

  beforeEach(() => {
    vi.useFakeTimers();
    vi.spyOn(window.navigator, 'onLine', 'get').mockReturnValue(true);
    TestBed.configureTestingModule({
      providers: [
        {
          provide: ENTORNO,
          useValue: { urlApi: '/api/v1', tokenTerminal: null, minutosInactividad: 15 },
        },
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    conexion = TestBed.inject(ConexionServicio);
    ctl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => {
    conexion.detener();
    vi.restoreAllMocks();
    vi.useRealTimers();
  });

  it('antes de la primera respuesta está «verificando», no en línea', () => {
    expect(conexion.estado()).toBe('verificando');
    expect(conexion.puedeCobrar()).toBe(true);
  });

  it('con /core/salud en ok: en línea', async () => {
    conexion.iniciar();
    await respuesta(OK);
    expect(conexion.estado()).toBe('en-linea');
    expect(conexion.baseCaida()).toBe(false);
  });

  it('sin respuesta del servidor de sucursal: «sin servidor» y no se puede cobrar', async () => {
    conexion.iniciar();
    ctl.expectOne(SALUD).error(new ProgressEvent('error'));
    await vi.advanceTimersByTimeAsync(0);
    expect(conexion.estado()).toBe('sin-servidor');
    expect(conexion.puedeCobrar()).toBe(false);
  });

  it('la salud que tarda más de lo permitido cuenta como sin servidor', async () => {
    conexion.iniciar();
    ctl.expectOne(SALUD);
    await vi.advanceTimersByTimeAsync(ESPERA_SALUD_MS);
    expect(conexion.estado()).toBe('sin-servidor');
  });

  it('con la base caída (estado degradado, código 200) también es «sin servidor», con su motivo', async () => {
    conexion.iniciar();
    await respuesta({ estado: 'degradado', servidor: 'ok', baseDatos: 'no-disponible' });
    expect(conexion.estado()).toBe('sin-servidor');
    expect(conexion.baseCaida()).toBe(true);
    expect(conexion.puedeCobrar()).toBe(false);
  });

  it('un 500 de salud es «sin servidor»', async () => {
    conexion.iniciar();
    await respuesta({}, { status: 500, statusText: 'x' });
    expect(conexion.estado()).toBe('sin-servidor');
  });

  it('sin internet con el servidor de sucursal arriba: «sin internet» y se puede cobrar', async () => {
    conexion.iniciar();
    await respuesta(OK);
    enLinea(false);
    expect(conexion.estado()).toBe('sin-internet');
    expect(conexion.puedeCobrar()).toBe(true);
    await respuesta(OK); // el cambio de red provoca una comprobación inmediata
    expect(conexion.estado()).toBe('sin-internet');
    enLinea(true);
    await respuesta(OK);
    expect(conexion.estado()).toBe('en-linea');
  });

  it('sin servidor gana a sin internet (el cobro depende del servidor de sucursal)', async () => {
    conexion.iniciar();
    await respuesta(OK);
    enLinea(false);
    ctl.expectOne(SALUD).error(new ProgressEvent('error'));
    await vi.advanceTimersByTimeAsync(0);
    expect(conexion.estado()).toBe('sin-servidor');
  });

  it('sincronizando y error de sincronización los informa SYN; ninguno bloquea el cobro', async () => {
    conexion.iniciar();
    await respuesta(OK);
    conexion.reportarSincronizacion('sincronizando', 4);
    expect(conexion.estado()).toBe('sincronizando');
    expect(conexion.pendientes()).toBe(4);
    conexion.reportarSincronizacion('error', 4);
    expect(conexion.estado()).toBe('error-sincronizacion');
    expect(conexion.puedeCobrar()).toBe(true);
    conexion.reportarSincronizacion('ninguna');
    expect(conexion.estado()).toBe('en-linea');
  });

  it('consulta cada 15 s y, con falla, cada 5 s hasta recuperarse', async () => {
    conexion.iniciar();
    ctl.expectOne(SALUD).error(new ProgressEvent('error'));
    await vi.advanceTimersByTimeAsync(INTERVALO_SALUD_FALLA_MS - 1);
    ctl.expectNone(SALUD);
    await vi.advanceTimersByTimeAsync(1);
    await respuesta(OK);
    expect(conexion.estado()).toBe('en-linea');
    await vi.advanceTimersByTimeAsync(INTERVALO_SALUD_MS - 1);
    ctl.expectNone(SALUD);
    await vi.advanceTimersByTimeAsync(1);
    ctl.expectOne(SALUD).flush(OK);
  });

  it('una falla de red en una petición provoca una comprobación inmediata; sin iniciar, no', async () => {
    conexion.reportarFallaDeRed();
    ctl.expectNone(SALUD);
    conexion.iniciar();
    await respuesta(OK);
    conexion.reportarFallaDeRed();
    ctl.expectOne(SALUD).flush(OK);
  });

  it('detener cancela las consultas', async () => {
    conexion.iniciar();
    await respuesta(OK);
    conexion.detener();
    await vi.advanceTimersByTimeAsync(INTERVALO_SALUD_MS * 3);
    ctl.expectNone(SALUD);
  });
});
