import { TestBed } from '@angular/core/testing';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { ANA } from '../../pruebas/ter-cat';
import {
  CRM,
  PENDIENTES,
  REGISTRAR,
  TAREA,
  TODAS,
  configurarCrm,
  pag,
  permisosCrm,
} from './ayudas-de-prueba';
import { Tareas } from './tareas';

const LISTA = `${CRM}/tareas?pagina=1&tamano=50&alcance=mias&estado=abierta`;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));

async function montar(permisos = permisosCrm(REGISTRAR)) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Tareas);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(LISTA).flush(pag([TAREA]));
  ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
}

/** Abre «Nueva tarea» y responde la primera página de responsables. */
async function abrir(m: Awaited<ReturnType<typeof montar>>) {
  boton(m.el, 'Nueva tarea')?.click();
  await m.esperar();
  m.ctl
    .expectOne((r) => r.url === `${CRM}/responsables` && !r.params.has('q'))
    .flush(pag([{ id: 'u-1', nombre: 'Luis Prueba' }]));
  await m.esperar();
}

async function elegirCliente(m: Awaited<ReturnType<typeof montar>>) {
  escribir(capa().querySelector('app-selector-tercero ui-busqueda input'), 'Ana');
  await esperarMs(400);
  await m.esperar();
  const q = m.ctl.expectOne((r) => r.url.endsWith('/ter/terceros') && r.params.get('q') === 'Ana');
  expect(q.request.params.get('rol')).toBe('cliente');
  expect(q.request.params.get('estado')).toBe('activo');
  q.flush({ datos: [ANA], pagina: 1, tamano: 20, total: 1 });
  await m.esperar();
  await elegirOpcion(m.esperar, capa(), 'Cliente', 'Ana Pérez');
}

/** Los cierres de quien descarta. */
const esc = () =>
  (capa().querySelector('.cdk-overlay-pane') as HTMLElement).dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }),
  );
const alerta = () => capa().querySelector<HTMLElement>('[role="alertdialog"]');
const responder = (texto: string) => boton(alerta() as HTMLElement, texto)?.click();

describe('Nueva tarea (IT-061, parte 2; SPEC-CRM-001 §6.1, punto 10; FR-CRM-002)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('el botón solo aparece con crm.actividad.registrar', async () => {
    const con = await montar();
    expect(boton(con.el, 'Nueva tarea')).not.toBeNull();
  });

  it('sin crm.actividad.registrar (solo consultar todas) el botón no está', async () => {
    const ctl = configurarCrm();
    await conSesion(ctl, permisosCrm(TODAS));
    const f = TestBed.createComponent(Tareas);
    f.detectChanges();
    await asentar(f);
    expect(boton(f.nativeElement as HTMLElement, 'Nueva tarea')).toBeNull();
  });

  it('cliente buscado en el servidor, responsable buscado con q, cuerpo exacto y clave de idempotencia', async () => {
    const m = await montar();
    await abrir(m);
    await elegirCliente(m);
    escribir(campoPorEtiqueta(capa(), 'Asunto de la tarea'), 'Llamar el lunes');
    escribir(campoPorEtiqueta(capa(), 'Fecha de compromiso'), '2026-12-07');
    escribir(capa().querySelector('app-selector-responsable ui-busqueda input'), 'Mar');
    await esperarMs(400);
    await m.esperar();
    m.ctl
      .expectOne((r) => r.url === `${CRM}/responsables` && r.params.get('q') === 'Mar')
      .flush(pag([{ id: 'u-2', nombre: 'Marta Prueba' }]));
    await m.esperar();
    await elegirOpcion(m.esperar, capa(), 'Responsable', 'Marta Prueba');
    boton(capa(), 'Guardar')?.click();
    await m.esperar();
    const r = m.ctl.expectOne(`${CRM}/tareas`);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({
      terceroId: 't-1',
      asunto: 'Llamar el lunes',
      responsableId: 'u-2',
      fechaCompromiso: '2026-12-07',
    });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush({ ...TAREA, id: 'ta-2' });
    await m.esperar();
    // La lista se vuelve a pedir con lo que el servidor dice ahora.
    m.ctl.expectOne(LISTA).flush(pag([TAREA]));
  });

  it('sin cliente, sin asunto o con una fecha falsa no sale nada y cada error queda en su campo', async () => {
    const m = await montar();
    await abrir(m);
    escribir(campoPorEtiqueta(capa(), 'Fecha de compromiso'), '2026-02-30');
    boton(capa(), 'Guardar')?.click();
    await m.esperar();
    m.ctl.expectNone(`${CRM}/tareas`);
    const t = capa().textContent ?? '';
    expect(t).toContain('Elija al cliente.');
    expect(t).toContain('Escriba el asunto de la tarea.');
    expect(t).toContain('Escriba una fecha válida: AAAA-MM-DD.');
  });

  it('con la respuesta perdida el cliente queda bloqueado junto con lo demás', async () => {
    const m = await montar();
    await abrir(m);
    await elegirCliente(m);
    escribir(campoPorEtiqueta(capa(), 'Asunto de la tarea'), 'Llamar');
    escribir(campoPorEtiqueta(capa(), 'Fecha de compromiso'), '2026-12-07');
    const controles = () =>
      Array.from(capa().querySelectorAll('app-selector-tercero :is(input, button)'));
    expect(controles().length).toBeGreaterThan(1);
    expect(controles().some((c) => c.matches(':disabled'))).toBe(false);
    boton(capa(), 'Guardar')?.click();
    await m.esperar();
    m.ctl.expectOne(`${CRM}/tareas`).error(new ProgressEvent('error'), { status: 0 });
    await m.esperar();
    expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(controles().every((c) => c.matches(':disabled'))).toBe(true);
  });

  it('si el servidor rechaza, lo escrito se queda y se explica', async () => {
    const m = await montar();
    await abrir(m);
    await elegirCliente(m);
    escribir(campoPorEtiqueta(capa(), 'Asunto de la tarea'), 'Texto que debe quedarse');
    escribir(campoPorEtiqueta(capa(), 'Fecha de compromiso'), '2026-12-07');
    boton(capa(), 'Guardar')?.click();
    await m.esperar();
    m.ctl
      .expectOne(`${CRM}/tareas`)
      .flush({ codigo: 'core.validacion', mensaje: 'x' }, { status: 422, statusText: 'x' });
    await m.esperar();
    expect(capa().querySelector('[data-error]')).not.toBeNull();
    expect(campoPorEtiqueta(capa(), 'Asunto de la tarea')?.value).toBe('Texto que debe quedarse');
  });

  it('regla 11 (IT-335, F1): en vuelo no cierra sin confirmar; confirmado, la lista se vuelve a pedir', async () => {
    const m = await montar();
    await abrir(m);
    await elegirCliente(m);
    escribir(campoPorEtiqueta(capa(), 'Asunto de la tarea'), 'Llamar');
    escribir(campoPorEtiqueta(capa(), 'Fecha de compromiso'), '2026-12-07');
    boton(capa(), 'Guardar')?.click();
    await m.esperar();
    const q = m.ctl.expectOne(`${CRM}/tareas`);
    esc();
    await m.esperar();
    expect(alerta()?.textContent).toContain('puede haber quedado guardado');
    responder('Cerrar sin confirmar');
    await m.esperar();
    expect(campoPorEtiqueta(capa(), 'Asunto de la tarea')).toBeNull();
    m.ctl.expectOne(LISTA).flush(pag([TAREA]));
    // La respuesta que llega tarde solo se avisa.
    q.flush({ ...TAREA, id: 'ta-2' });
    await m.esperar();
    m.ctl.match(`${CRM}/pendientes`).forEach((p) => p.flush(PENDIENTES));
  });
});
