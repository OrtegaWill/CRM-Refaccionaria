import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { EjecucionDeLaOrden } from './ejecucion';

/** Datos ficticios. */
const BASE = `${TAL}/ordenes/o-1`;
const LINEA = {
  lineaId: 'l-mo',
  numero: 2,
  tipo: 'manoObra',
  codigo: 'MO-FRENOS',
  descripcion: 'Ajuste de frenos',
  unidadMedida: 'SERV',
  almacenId: null,
  estado: 'autorizada',
  presupuestada: 1,
  autorizada: 1,
  reservada: 0,
  porSurtir: 0,
  entregada: 0,
  consumida: 0,
  devuelta: 0,
  noRequerida: 0,
  cobrada: 0,
  sustituyeAId: null,
  sustitutas: [],
};
const REFACCION = { ...LINEA, lineaId: 'l-rf', tipo: 'refaccion', descripcion: 'Balata' };
const PROPUESTA = { ...LINEA, lineaId: 'l-pr', estado: 'propuesta', descripcion: 'Propuesta' };
const ACTIVIDAD = {
  id: 'a-1',
  ordenId: 'o-1',
  lineaId: 'l-mo',
  clase: 'trabajo',
  descripcion: 'Cambiar balatas',
  tecnico: { id: 't-1', nombre: 'Técnico Ficticio' },
  estado: 'pausada',
  tiempoEstimadoMin: 60,
  minutosReales: 45,
  tramos: [
    {
      id: 'tr-1',
      inicio: '2026-12-10T16:00:00Z',
      fin: '2026-12-10T16:45:00Z',
      motivoPausa: 'Comida',
      corregido: null,
      version: 3,
    },
  ],
  version: 4,
};
const TERMINADA = { ...ACTIVIDAD, id: 'a-2', estado: 'terminada', descripcion: 'Revisión' };

const POR_LINEA = ['cancelarLinea', 'registrarActividad'];

async function montar(permisos: string[], acciones: string[] = [], estado = 'enProceso') {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal('tal.orden.consultar', ...permisos));
  const f = TestBed.createComponent(EjecucionDeLaOrden);
  f.componentRef.setInput('orden', { ...ORDEN, estado, acciones, version: 5 });
  const avisos: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => avisos.push(v));
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${BASE}/lineas`).flush({ elementos: [LINEA, REFACCION, PROPUESTA] });
  ctl.expectOne(`${BASE}/actividades`).flush({ elementos: [ACTIVIDAD, TERMINADA] });
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, avisos };
}
type Montado = Awaited<ReturnType<typeof montar>>;
const pulsar = async (m: Montado, selector: string) => {
  m.el.querySelector<HTMLButtonElement>(selector)!.click();
  await asentar(m.f);
};
const poner = async (m: Montado, selector: string, valor: string) => {
  escribir(m.el.querySelector(selector), valor);
  await asentar(m.f);
};
const releer = async (m: Montado) => {
  m.ctl.expectOne(`${BASE}/lineas`).flush({ elementos: [LINEA] });
  m.ctl.expectOne(`${BASE}/actividades`).flush({ elementos: [] });
  await asentar(m.f);
};
const TODOS = ['tal.presupuesto.elaborar', 'tal.actividad.registrar', 'tal.asignacion.administrar'];

describe('Mano de obra y actividades (IT-602; SPEC-TAL-003 §6.1 punto 4)', () => {
  afterEach(() => limpiar());

  it('solo consultar: lista sin botones; solo la mano de obra autorizada', async () => {
    const m = await montar([]);
    expect(m.el.querySelector('[data-linea="l-mo"]')!.textContent).toContain('Ajuste de frenos');
    expect(m.el.querySelector('[data-linea="l-rf"]')).toBeNull();
    expect(m.el.querySelector('[data-linea="l-pr"]')).toBeNull();
    expect(m.el.querySelector('[data-actividad="a-1"]')!.textContent).toContain('En pausa');
    expect(m.el.querySelector('[data-cancelar-linea]')).toBeNull();
    expect(m.el.querySelector('[data-cancelar-actividad]')).toBeNull();
    expect(m.el.querySelector('[data-corregir-tramo]')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('cancelar línea y actividad salen de `acciones`, no del estado ni del permiso', async () => {
    const sin = await montar(TODOS, ['registrarActividad']);
    expect(sin.el.querySelector('[data-cancelar-linea]')).toBeNull();
    expect(sin.el.querySelector('[data-cancelar-actividad]')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const solo = await montar(TODOS, ['cancelarLinea']);
    expect(solo.el.querySelector('[data-cancelar-linea]')).not.toBeNull();
    expect(solo.el.querySelector('[data-cancelar-actividad]')).toBeNull();
  });

  it('con la orden entregada no se cancela ni se corrige', async () => {
    const entregada = await montar(TODOS, [], 'entregada');
    expect(entregada.el.querySelector('[data-cancelar-linea]')).toBeNull();
    expect(entregada.el.querySelector('[data-cancelar-actividad]')).toBeNull();
    expect(entregada.el.querySelector('[data-corregir-tramo]')).toBeNull();
  });

  it('cancelar línea: pide motivo y manda { motivo, version } con Idempotency-Key', async () => {
    const m = await montar(TODOS, POR_LINEA);
    await pulsar(m, '[data-cancelar-linea]');
    await pulsar(m, '[data-form-linea] [data-confirmar]');
    expect(m.el.querySelector('[data-error-captura]')!.textContent).toContain('motivo');
    m.ctl.expectNone(`${BASE}/lineas/l-mo/cancelar`);
    await poner(m, '[data-motivo]', '  El cliente ya no la quiere ');
    expect(await violacionesAxe(m.el)).toEqual([]);
    await pulsar(m, '[data-form-linea] [data-confirmar]');
    const r = m.ctl.expectOne(`${BASE}/lineas/l-mo/cancelar`);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({ motivo: 'El cliente ya no la quiere', version: 5 });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush({
      lineaId: 'l-mo',
      estado: 'cancelada',
      motivo: 'x',
      estadoOrden: 'enProceso',
      version: 6,
    });
    await asentar(m.f);
    await releer(m);
    expect(m.avisos).toEqual([6]);
    expect(m.el.querySelector('[data-hecho]')!.textContent).toContain('quedó cancelada');
    expect(m.el.querySelector('[data-form-linea]')).toBeNull();
  });

  it('cancelar línea con actividades abiertas: el texto habla de la línea, no de reasignar', async () => {
    const m = await montar(TODOS, POR_LINEA);
    await pulsar(m, '[data-cancelar-linea]');
    await poner(m, '[data-motivo]', 'Se hizo menos');
    await pulsar(m, '[data-form-linea] [data-confirmar]');
    m.ctl
      .expectOne(`${BASE}/lineas/l-mo/cancelar`)
      .flush(
        { codigo: 'tal.asignacion.actividad_abierta', mensaje: 'x', actividades: ['a-1'] },
        { status: 422, statusText: 'x' },
      );
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-envio]')!.textContent).toContain(
      'termínelas o cancélelas antes de cancelar la línea',
    );
    expect(m.el.querySelector('[data-form-linea]')).not.toBeNull();
  });

  it('cancelar actividad sin respuesta: queda por confirmar y se repite con la misma clave', async () => {
    const m = await montar(TODOS, POR_LINEA);
    await pulsar(m, '[data-cancelar-actividad]');
    await poner(m, '[data-motivo]', 'Ya no se necesita');
    await pulsar(m, '[data-form-actividad] [data-confirmar]');
    const r1 = m.ctl.expectOne(`${BASE}/actividades/a-1/cancelar`);
    expect(r1.request.body).toEqual({ motivo: 'Ya no se necesita' });
    const clave = r1.request.headers.get('Idempotency-Key');
    r1.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(m.el.querySelector<HTMLButtonElement>('[data-form-actividad] [data-no]')!.disabled).toBe(
      true,
    );
    expect(
      m.el.querySelector<HTMLButtonElement>('[data-form-actividad] [data-confirmar]')!.disabled,
    ).toBe(true);
    await pulsar(m, '[data-repetir-envio]');
    const r2 = m.ctl.expectOne(`${BASE}/actividades/a-1/cancelar`);
    expect(r2.request.body).toEqual({ motivo: 'Ya no se necesita' });
    expect(r2.request.headers.get('Idempotency-Key')).toBe(clave);
    r2.flush({
      actividad: { ...ACTIVIDAD, estado: 'cancelada' },
      estadoOrden: 'enProceso',
      version: 6,
    });
    await asentar(m.f);
    await releer(m);
    expect(m.el.querySelector('[data-por-confirmar]')).toBeNull();
    expect(m.avisos).toEqual([6]);
  });

  it('cancelar actividad que ya cambió (409): relee y avisa a la ficha', async () => {
    const m = await montar(TODOS, POR_LINEA);
    await pulsar(m, '[data-cancelar-actividad]');
    await poner(m, '[data-motivo]', 'Ya no se necesita');
    await pulsar(m, '[data-form-actividad] [data-confirmar]');
    m.ctl
      .expectOne(`${BASE}/actividades/a-1/cancelar`)
      .flush(
        { codigo: 'tal.actividad.transicion_invalida', mensaje: 'x' },
        { status: 409, statusText: 'x' },
      );
    await asentar(m.f);
    await releer(m);
    expect(m.avisos).toEqual([null]);
    expect(m.el.querySelector('[data-error-envio]')!.textContent).toContain('ya cambió de estado');
  });

  it('corregir tramo pide tal.asignacion.administrar', async () => {
    const m = await montar(['tal.actividad.registrar', 'tal.presupuesto.elaborar'], POR_LINEA);
    expect(m.el.querySelector('[data-corregir-tramo]')).toBeNull();
  });

  it('corregir tramo: valida fin, manda la versión del tramo y enseña el traslape en su campo', async () => {
    const m = await montar(TODOS, POR_LINEA);
    await pulsar(m, '[data-corregir-tramo]');
    expect(m.el.querySelector<HTMLInputElement>('[data-inicio]')!.value).not.toBe('');
    await poner(m, '[data-inicio]', '2026-12-10T10:00');
    await poner(m, '[data-fin]', '2026-12-10T09:00');
    await poner(m, '[data-motivo]', 'Se olvidó pausar');
    await pulsar(m, '[data-form-tramo] [data-confirmar]');
    expect(m.el.textContent).toContain('posterior al inicio');
    m.ctl.expectNone(`${BASE}/actividades/a-1/tramos/tr-1/corregir`);
    await poner(m, '[data-fin]', '2026-12-10T11:30');
    expect(await violacionesAxe(m.el)).toEqual([]);
    await pulsar(m, '[data-form-tramo] [data-confirmar]');
    const r = m.ctl.expectOne(`${BASE}/actividades/a-1/tramos/tr-1/corregir`);
    expect(r.request.body).toEqual({
      inicio: new Date(2026, 11, 10, 10, 0).toISOString(),
      fin: new Date(2026, 11, 10, 11, 30).toISOString(),
      motivo: 'Se olvidó pausar',
      version: 3,
    });
    r.flush(
      {
        codigo: 'tal.actividad.tramo_traslapado',
        mensaje: 'El tramo se encima con otro tramo del mismo técnico.',
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    const inicio = m.el.querySelector('[data-inicio]')!;
    expect(inicio.getAttribute('aria-invalid')).toBe('true');
    expect(m.el.querySelector('#ejec-inicio-error')!.textContent).toContain('se encima');
  });

  it('teclado: Escape cierra el formulario y el foco vuelve al botón que lo abrió', async () => {
    const m = await montar(TODOS, POR_LINEA);
    await pulsar(m, '[data-cancelar-actividad]');
    await new Promise((r) => setTimeout(r));
    expect(document.activeElement?.id).toBe('ejec-motivo');
    m.el
      .querySelector('[data-form-actividad]')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await asentar(m.f);
    await new Promise((r) => setTimeout(r));
    expect(m.el.querySelector('[data-form-actividad]')).toBeNull();
    expect(document.activeElement?.getAttribute('data-abre')).toBe('actividad-a-1');
  });
});
