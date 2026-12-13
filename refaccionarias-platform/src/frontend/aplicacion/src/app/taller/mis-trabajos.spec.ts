import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { MisTrabajos } from './mis-trabajos';

// IT-555 (OC-25; SPEC-TAL-003 §6.1 puntos 4 y 11): «Mis trabajos», pensada para 390 px.
const HORA_DEL_SERVIDOR = 'Sun, 06 Dec 2026 11:30:00 GMT';
const TRABAJO = {
  id: 'a-1',
  ordenId: 'o-1',
  folio: 'S-000001',
  unidad: { identificador: 'ECO-1', descripcion: 'Unidad de prueba' },
  clase: 'trabajo',
  descripcion: 'Cambiar balatas ficticias',
  estado: 'pendiente',
  estadoOrden: 'autorizada',
  fechaPrometida: null,
  tiempoEstimadoMin: 90,
  minutosReales: 0,
  tramoAbiertoDesde: null,
  refaccionesPendientes: 2,
  version: 1,
};
const CORRIENDO = {
  ...TRABAJO,
  id: 'a-2',
  ordenId: 'o-2',
  folio: 'S-000002',
  descripcion: 'Revisar motor ficticio',
  estado: 'enCurso',
  tramoAbiertoDesde: '2026-12-06T10:00:00Z',
};
const TODOS = [
  'tal.orden.consultar',
  'tal.actividad.registrar',
  'tal.refaccion.solicitar',
  'tal.diagnostico.registrar',
];
const pagina = (datos: object[]) => ({ datos, total: datos.length, pagina: 1, tamano: 200 });
const esMias = (x: { url: string }) => x.url === `${TAL}/mis-actividades`;
const respuesta = { actividad: {}, estadoOrden: 'enProceso', version: 2 };

async function montar(trabajos: object[] = [TRABAJO], permisos = TODOS) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(MisTrabajos);
  f.detectChanges();
  ctl.expectOne(esMias).flush(pagina(trabajos), { headers: { Date: HORA_DEL_SERVIDOR } });
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type Montado = Awaited<ReturnType<typeof montar>>;
const pulsar = async (m: Montado, selector: string) => {
  m.el.querySelector<HTMLElement>(selector)!.click();
  await asentar(m.f);
};
const releer = async (m: Montado, trabajos: object[]) => {
  m.ctl.expectOne(esMias).flush(pagina(trabajos), { headers: { Date: HORA_DEL_SERVIDOR } });
  await asentar(m.f);
};
const url = (orden: string, actividad: string, accion: string) =>
  `${TAL}/ordenes/${orden}/actividades/${actividad}/${accion}`;

describe('Mis trabajos (IT-555; OC-25, SPEC-TAL-003 §6.1 punto 11)', () => {
  afterEach(() => {
    vi.useRealTimers();
    limpiar();
  });

  it('el cronómetro usa la hora del servidor, aunque el reloj del aparato esté mal', async () => {
    vi.useFakeTimers({
      toFake: ['Date', 'setInterval', 'clearInterval', 'performance'],
      now: new Date('2030-05-01T00:00:00Z'),
    });
    const m = await montar([CORRIENDO]);
    expect(m.el.querySelector('[data-cronometro]')!.textContent).toContain('1:30:00');
    vi.advanceTimersByTime(2000);
    vi.setSystemTime(new Date('2001-01-01T00:00:00Z'));
    vi.advanceTimersByTime(1000);
    await asentar(m.f);
    expect(m.el.querySelector('[data-cronometro]')!.textContent).toContain('1:30:03');
  });

  it('un botón grande según el estado; sin importes aunque el servidor los mandara; axe', async () => {
    const m = await montar([{ ...TRABAJO, precio: 1234.5, importe: 999, costo: 777 }]);
    expect(m.el.querySelector('[data-comenzar]')).not.toBeNull();
    expect(m.el.querySelector('[data-terminar]')).toBeNull();
    expect(m.el.textContent).not.toMatch(/\$|1234|999|777/);
    expect(m.el.querySelector('[data-adicional]')!.getAttribute('href')).toBe(
      '/taller/ordenes/o-1?pestana=diagnostico',
    );
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('con otra actividad corriendo pregunta antes; al confirmar pausa esa y comienza esta', async () => {
    const m = await montar([CORRIENDO, TRABAJO]);
    await pulsar(m, '[data-trabajo="a-1"] [data-comenzar]');
    m.ctl.expectNone((x) => x.method === 'POST');
    expect(m.el.querySelector('[data-pregunta]')!.textContent).toContain('S-000002');
    await pulsar(m, '[data-pausar-y-comenzar]');
    const pausa = m.ctl.expectOne(url('o-2', 'a-2', 'pausar'));
    expect(pausa.request.body).toEqual({ motivo: 'Comenzó otro trabajo (orden S-000001).' });
    pausa.flush(respuesta);
    await asentar(m.f);
    await releer(m, [{ ...CORRIENDO, estado: 'pausada' }, TRABAJO]);
    const inicio = m.ctl.expectOne(url('o-1', 'a-1', 'iniciar'));
    expect(inicio.request.headers.get('Idempotency-Key')).toBeTruthy();
    inicio.flush(respuesta);
    await asentar(m.f);
    await releer(m, [{ ...TRABAJO, estado: 'enCurso' }]);
    expect(m.el.querySelector('[data-hecho]')!.textContent).toContain('comenzado');
  });

  it('409 tal.tecnico.con_actividad_en_curso: relee y ofrece pausar esa', async () => {
    const m = await montar([TRABAJO]);
    await pulsar(m, '[data-comenzar]');
    m.ctl.expectOne(url('o-1', 'a-1', 'iniciar')).flush(
      {
        codigo: 'tal.tecnico.con_actividad_en_curso',
        actividadId: 'a-2',
        folio: 'S-000002',
        descripcion: 'x',
      },
      { status: 409, statusText: 'x' },
    );
    await asentar(m.f);
    await releer(m, [CORRIENDO, TRABAJO]);
    expect(m.el.querySelector('[data-pregunta]')).not.toBeNull();
    m.ctl.expectNone((x) => x.method === 'POST');
  });

  it('terminar pide responder si quedó hecho y manda solo lo escrito', async () => {
    const m = await montar([CORRIENDO]);
    await pulsar(m, '[data-terminar]');
    await pulsar(m, '[data-guardar]');
    expect(m.el.querySelector('[data-error-captura]')!.textContent).toContain('quedó hecho');
    m.ctl.expectNone((x) => x.method === 'POST');
    await pulsar(m, '[data-hecho-si]');
    await pulsar(m, '[data-guardar]');
    const r = m.ctl.expectOne(url('o-2', 'a-2', 'terminar'));
    expect(r.request.body).toEqual({ lineaRealizada: true });
    r.flush(respuesta);
    await asentar(m.f);
    await releer(m, []);
    expect(m.el.textContent).toContain('No tiene trabajos pendientes');
  });

  it('incidencia sin respuesta: se repite con el mismo actividadId y la misma clave', async () => {
    const m = await montar([CORRIENDO]);
    await pulsar(m, '[data-incidencia]');
    escribir(m.el.querySelector('[data-descripcion]'), 'Tornillo roto ficticio');
    await asentar(m.f);
    await pulsar(m, '[data-guardar]');
    const primero = m.ctl.expectOne(`${TAL}/ordenes/o-2/incidencias`);
    primero.flush(null, { status: 503, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector<HTMLButtonElement>('[data-guardar]')!.disabled).toBe(true);
    await pulsar(m, '[data-repetir-envio]');
    const segundo = m.ctl.expectOne(`${TAL}/ordenes/o-2/incidencias`);
    expect(segundo.request.body).toEqual(primero.request.body);
    expect((segundo.request.body as Record<string, unknown>)['actividadId']).toBeTruthy();
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    segundo.flush(respuesta, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    await releer(m, [CORRIENDO]);
    expect(m.el.querySelector('[data-hecho]')!.textContent).toContain('Incidencia reportada');
  });

  it('pedir refacciones solicita todo lo pendiente; sin permiso no aparece', async () => {
    const m = await montar([TRABAJO]);
    await pulsar(m, '[data-pedir]');
    const r = m.ctl.expectOne(`${TAL}/ordenes/o-1/solicitudes-surtido`);
    expect(r.request.body).toEqual({ lineas: [] });
    r.flush({ lineas: [], estadoOrden: 'autorizada', version: 3 });
    await asentar(m.f);
    await releer(m, [TRABAJO]);
    limpiar();
    TestBed.resetTestingModule();
    const sin = await montar([TRABAJO], ['tal.actividad.registrar']);
    expect(sin.el.querySelector('[data-pedir]')).toBeNull();
    expect(sin.el.querySelector('[data-adicional]')).toBeNull();
  });
});
