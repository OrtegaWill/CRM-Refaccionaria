import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NotificacionServicio } from '@ui';
import { ENTORNO } from '../configuracion/entorno';
import { ALMACEN_IDENTIDAD, AlmacenIdentidad, IdentidadPc } from '../dispositivo/almacen-identidad';
import { generarPar } from '../dispositivo/claves';
import { DispositivoServicio } from '../dispositivo/dispositivo.servicio';
import { EquipoServicio } from '../dispositivo/equipo.servicio';
import { interceptorSesion } from './sesion.interceptor';
import { SesionServicio } from './sesion.servicio';

const API = '/api/v1';

function tokens(n: number) {
  return {
    tipoToken: 'Bearer',
    tokenAcceso: `acceso-${n}`,
    accesoVenceEn: new Date(Date.now() + 15 * 60_000).toISOString(),
    tokenRenovacion: `renovacion-${n}`,
    renovacionVenceEn: new Date(Date.now() + 12 * 3_600_000).toISOString(),
  };
}
const inicio = () => ({
  sesionId: 's1',
  usuarioId: 'u1',
  sucursalId: 'suc1',
  debeCambiarContrasena: false,
  tokens: tokens(1),
});

/** Equipo con (o sin) identidad del método anterior; el servidor lo reconoce por su certificado. */
async function preparar(conIdentidadAnterior: boolean) {
  const par = await generarPar();
  const almacen: AlmacenIdentidad = {
    leer: async (): Promise<IdentidadPc | null> =>
      conIdentidadAnterior
        ? {
            dispositivoId: 'pc-anterior',
            par,
            sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
            tipo: 'caja',
          }
        : null,
    guardar: async () => undefined,
    borrar: async () => undefined,
  };
  TestBed.configureTestingModule({
    providers: [
      { provide: ENTORNO, useValue: { urlApi: API, banderas: { pcConParDeClaves: true } } },
      { provide: ALMACEN_IDENTIDAD, useValue: almacen },
      { provide: NotificacionServicio, useValue: { mostrar: vi.fn() } },
      provideHttpClient(withInterceptors([interceptorSesion])),
      provideHttpClientTesting(),
    ],
  });
  await TestBed.inject(DispositivoServicio).cargar();
  const ctl = TestBed.inject(HttpTestingController);
  const equipo = TestBed.inject(EquipoServicio);
  const consulta = equipo.consultar();
  ctl.expectOne(`${API}/syn/equipo`).flush({
    autorizado: true,
    dispositivoId: 'eq-1',
    nombre: 'Caja 1',
    tipo: 'caja',
    sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
  });
  await consulta;
  return { ctl, equipo, sesion: TestBed.inject(SesionServicio), http: TestBed.inject(HttpClient) };
}

async function peticion(ctl: HttpTestingController, url: string) {
  for (let i = 0; i < 400; i++) {
    const m = ctl.match(url);
    if (m.length) return m[0];
    await new Promise<void>((r) => setTimeout(r, 5));
  }
  throw new Error(`No llegó la petición ${url}`);
}

async function conSesion(conIdentidadAnterior = false) {
  const c = await preparar(conIdentidadAnterior);
  const p = c.sesion.iniciar('ana', 'secreta-123');
  (await peticion(c.ctl, `${API}/core/sesiones`)).flush(inicio());
  await p;
  c.ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
  return c;
}

describe('Sesión con el equipo autorizado por su certificado (IT-850; enmienda de SPEC-SYN-001 §6.3.3)', () => {
  afterEach(() => TestBed.inject(SesionServicio).cerrarLocal('usuario'));

  for (const conIdentidadAnterior of [false, true]) {
    it(`criterio 2 y M1: iniciar no pide desafío y el cuerpo no lleva \`dispositivo\` (${conIdentidadAnterior ? 'con' : 'sin'} identidad anterior)`, async () => {
      const { sesion, ctl } = await preparar(conIdentidadAnterior);
      const p = sesion.iniciar('ana', 'secreta-123');
      const s = await peticion(ctl, `${API}/core/sesiones`);
      ctl.expectNone(`${API}/syn/desafios`);
      expect(s.request.body).toEqual({ nombreAcceso: 'ana', contrasena: 'secreta-123' });
      s.flush(inicio());
      expect(await p).toEqual({ correcto: true, debeCambiarContrasena: false });
      ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: [] });
    });
  }

  it('criterio 3 y M2: renovar no pide desafío y manda solo `{ tokenRenovacion }`', async () => {
    const { sesion, ctl } = await conSesion(true);
    const p = sesion.renovar();
    const r = await peticion(ctl, `${API}/core/sesiones/renovar`);
    ctl.expectNone(`${API}/syn/desafios`);
    expect(r.request.body).toEqual({ tokenRenovacion: 'renovacion-1' });
    r.flush(tokens(2));
    expect(await p).toBe('renovada');
  });

  it('criterio 10 y DEC-090: un 403 revocada con la sesión abierta revoca la terminal y conserva la pantalla', async () => {
    const { sesion, ctl, http } = await conSesion();
    http.get(`${API}/ven/documentos`).subscribe({ error: () => undefined });
    ctl
      .expectOne(`${API}/ven/documentos`)
      .flush(
        { codigo: 'core.sesion.dispositivo_no_autorizado', motivo: 'revocada' },
        { status: 403, statusText: 'Forbidden' },
      );
    await Promise.resolve();
    expect(sesion.estado()).toBe('terminal-no-autorizada');
    expect(sesion.motivoTerminal()).toBe('revocada');
  });

  it('con el equipo sin certificado (método anterior) iniciar sigue pidiendo el desafío, como hoy', async () => {
    const { sesion, ctl, equipo } = await preparar(true);
    const c = equipo.consultar();
    ctl.expectOne(`${API}/syn/equipo`).flush({ autorizado: false, motivo: 'sin-certificado' });
    await c;
    void sesion.iniciar('ana', 'secreta-123');
    const d = await peticion(ctl, `${API}/syn/desafios`);
    expect(d.request.body).toEqual({ dispositivoId: 'pc-anterior' });
  });
});
