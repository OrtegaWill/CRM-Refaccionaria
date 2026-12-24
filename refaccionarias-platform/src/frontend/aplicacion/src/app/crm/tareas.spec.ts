import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  componenteDe,
  conSesion,
  contieneTexto,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import {
  CRM,
  PENDIENTES,
  REGISTRAR,
  TAREA,
  TODAS,
  cambiarConsulta,
  configurarCrm,
  pag,
  permisosCrm,
} from './ayudas-de-prueba';
import { Tareas } from './tareas';

const LISTA = `${CRM}/tareas`;
const PEND = `${CRM}/pendientes`;

async function montar(permisos = permisosCrm(REGISTRAR), data: Record<string, unknown> = {}) {
  const ctl = configurarCrm(data);
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Tareas);
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

/** Responde la lista inicial y los pendientes (los números de los filtros). */
async function cargar(m: Awaited<ReturnType<typeof montar>>, datos: object[] = [TAREA]) {
  m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50&alcance=mias&estado=abierta`).flush(pag(datos));
  m.ctl.expectOne(PEND).flush(PENDIENTES);
  await asentar(m.f);
}

describe('Tareas (IT-061; SPEC-CRM-001 §6.1, puntos 5 y 10; P20)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las tareas con su situación del servidor y los números de los filtros', async () => {
    const m = await montar();
    await cargar(m);
    expect(m.el.textContent).toContain('Llamar para confirmar el pedido');
    expect(m.el.textContent).toContain('Ana Pérez');
    expect(m.el.textContent).toContain('COT-000009');
    expect(m.el.textContent).toContain('10/12/2026');
    // Insignia con texto, no solo color.
    expect(m.el.textContent).toContain('Por vencer');
    expect(m.el.textContent).toContain('Vencidas (2)');
    expect(m.el.textContent).toContain('Hoy (1)');
    expect(m.el.textContent).toContain('Por vencer (4)');
  });

  it('vacío: «No tiene tareas pendientes.»', async () => {
    const m = await montar();
    await cargar(m, []);
    expect(m.el.textContent).toContain('No tiene tareas pendientes.');
  });

  it('error: aviso con «Reintentar», nunca una lista vacía ni un cero', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50&alcance=mias&estado=abierta`)
      .flush({}, { status: 500, statusText: 'x' });
    m.ctl.expectOne(PEND).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.textContent).not.toContain('No tiene tareas pendientes.');
    expect(m.el.textContent).not.toContain('Vencidas (0)');
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50&alcance=mias&estado=abierta`).flush(pag([TAREA]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Llamar para confirmar el pedido');
  });

  it('cada filtro manda lo suyo: vencidas, cerradas y la página', async () => {
    const m = await montar();
    await cargar(m);
    const radio = (t: string) =>
      Array.from(m.el.querySelectorAll<HTMLElement>('[role="radio"]')).find((r) =>
        (r.textContent ?? '').includes(t),
      );
    radio('Vencidas')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50&alcance=mias&estado=abierta&vencimiento=vencida`)
      .flush(pag([]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Nada coincide. Quite filtros.');
    radio('Cerradas')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50&alcance=mias&estado=cerrada`).flush(pag([]));
    await asentar(m.f);
  });

  it('respuestas fuera de orden: la vieja que llega tarde no pisa a la última', async () => {
    const m = await montar();
    await cargar(m);
    const radio = (t: string) =>
      Array.from(m.el.querySelectorAll<HTMLElement>('[role="radio"]')).find((r) =>
        (r.textContent ?? '').includes(t),
      );
    radio('Vencidas')?.click();
    await asentar(m.f);
    radio('Hoy')?.click();
    await asentar(m.f);
    const vieja = m.ctl.expectOne(
      `${LISTA}?pagina=1&tamano=50&alcance=mias&estado=abierta&vencimiento=vencida`,
    );
    const nueva = m.ctl.expectOne(
      `${LISTA}?pagina=1&tamano=50&alcance=mias&estado=abierta&vencimiento=hoy`,
    );
    nueva.flush(pag([{ ...TAREA, id: 'ta-hoy', asunto: 'Tarea de hoy' }]));
    await asentar(m.f);
    vieja.flush(pag([{ ...TAREA, id: 'ta-vieja', asunto: 'Tarea vencida vieja' }]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Tarea de hoy');
    expect(m.el.textContent).not.toContain('Tarea vencida vieja');
  });

  it('sin ningún permiso de CRM no se consulta nada y se explica', async () => {
    const m = await montar(permisosCrm('ter.tercero.consultar'));
    expect(m.el.textContent).toContain('No tienes permiso para ver las tareas');
    m.ctl.expectNone(LISTA);
  });

  it('«Equipo» solo con consultar_todas: lista sin selector de responsables ni petición de responsables (IT-078; BR-CORE-003)', async () => {
    const m = await montar(permisosCrm(TODAS), { alcance: 'equipo' });
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50&alcance=equipo&estado=abierta`)
      .flush(pag([TAREA]));
    await asentar(m.f);
    expect(m.el.querySelector('app-selector-responsable')).toBeNull();
    expect(m.el.querySelector('[data-sin-responsable]')).not.toBeNull();
    m.ctl.expectNone((r) => r.url === `${CRM}/responsables`);
  });

  it('«Equipo» sin consultar_todas no pide nada; con ella manda alcance=equipo y los filtros', async () => {
    const sin = await montar(permisosCrm(REGISTRAR), { alcance: 'equipo' });
    expect(sin.el.textContent).toContain('No tienes permiso para ver las tareas');
    sin.ctl.expectNone(LISTA);
    TestBed.resetTestingModule();
    const m = await montar(permisosCrm(REGISTRAR, TODAS), { alcance: 'equipo' });
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50&alcance=equipo&estado=abierta`)
      .flush(pag([TAREA]));
    m.ctl
      .expectOne((r) => r.url === `${CRM}/responsables`)
      .flush(pag([{ id: 'u-2', nombre: 'Marta Prueba' }]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Luis Prueba');
    (m.el.querySelector('[data-sin-responsable]') as HTMLInputElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50&alcance=equipo&sinResponsable=true&estado=abierta`)
      .flush(pag([]));
  });

  it('H-7 (SPEC-CRM-001 §6.1 punto 5): «Sin responsable» solo en Abiertas; en Cerradas se oculta, se apaga y no pide sinResponsable', async () => {
    const m = await montar(permisosCrm(REGISTRAR, TODAS), { alcance: 'equipo' });
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50&alcance=equipo&estado=abierta`)
      .flush(pag([TAREA]));
    m.ctl
      .expectOne((r) => r.url === `${CRM}/responsables`)
      .flush(pag([{ id: 'u-2', nombre: 'Marta Prueba' }]));
    await asentar(m.f);
    (m.el.querySelector('[data-sin-responsable]') as HTMLInputElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50&alcance=equipo&sinResponsable=true&estado=abierta`)
      .flush(pag([]));
    await asentar(m.f);
    Array.from(m.el.querySelectorAll<HTMLElement>('[role="radio"]'))
      .find((r) => (r.textContent ?? '').includes('Cerradas'))
      ?.click();
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-responsable]')).toBeNull();
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50&alcance=equipo&estado=cerrada`).flush(pag([]));
    await asentar(m.f);
  });

  it('IT-870: «Todas» en Mis tareas y en Equipo pide estado=todos, sin vencimiento ni «Situación»', async () => {
    let m = await montar();
    await cargar(m);
    const opcion = (grupo: string, t: string) =>
      Array.from(m.el.querySelectorAll<HTMLElement>(`[aria-label="${grupo}"] [role="radio"]`)).find(
        (r) => (r.textContent ?? '').trim().startsWith(t),
      );
    opcion('Situación', 'Vencidas')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50&alcance=mias&estado=abierta&vencimiento=vencida`)
      .flush(pag([]));
    await asentar(m.f);
    opcion('Estado de las tareas', 'Todas')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50&alcance=mias&estado=todos`).flush(pag([]));
    await asentar(m.f);
    expect(m.el.querySelector('[aria-label="Situación"]')).toBeNull();
    expect(m.el.textContent).not.toContain('No tiene tareas pendientes.');
    TestBed.resetTestingModule();
    m = await montar(permisosCrm(REGISTRAR, TODAS), { alcance: 'equipo' });
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50&alcance=equipo&estado=abierta`)
      .flush(pag([TAREA]));
    m.ctl
      .expectOne((r) => r.url === `${CRM}/responsables`)
      .flush(pag([{ id: 'u-2', nombre: 'Marta Prueba' }]));
    await asentar(m.f);
    (m.el.querySelector('[data-sin-responsable]') as HTMLInputElement).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50&alcance=equipo&sinResponsable=true&estado=abierta`)
      .flush(pag([]));
    await asentar(m.f);
    opcion('Estado de las tareas', 'Todas')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50&alcance=equipo&estado=todos`).flush(pag([]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-responsable]')).toBeNull();
  });

  it('el panel de la tarea abre, y no hay axe violaciones con el panel abierto', async () => {
    const m = await montar();
    await cargar(m);
    componenteDe<{ abrir(t: unknown): void }>(m.el).abrir(TAREA);
    await asentar(m.f);
    expect(capa().querySelector('[data-resumen]')).not.toBeNull();
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});

describe('Aviso «Ir al origen» de una tarea (IT-634; AC-CRM-08; SPEC-CRM-001 §6.1, punto 5)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  const DETALLE = (id: string) => `${CRM}/tareas/${id}`;
  const LISTA_MIAS = `${LISTA}?pagina=1&tamano=50&alcance=mias&estado=abierta`;

  async function montarEn(consulta: Record<string, string>, permisos = permisosCrm(REGISTRAR)) {
    const ctl = configurarCrm({}, {}, consulta);
    await conSesion(ctl, permisos);
    const f = TestBed.createComponent(Tareas);
    f.detectChanges();
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('llegar con ?id= abre el panel de una tarea que no está en la primera página', async () => {
    const m = await montarEn({ id: 'ta-9' });
    m.ctl.expectOne(LISTA_MIAS).flush(pag([TAREA]));
    m.ctl.expectOne(PEND).flush(PENDIENTES);
    m.ctl.expectOne(DETALLE('ta-9')).flush({ ...TAREA, id: 'ta-9' });
    await asentar(m.f);
    expect(capa().querySelector('[data-resumen]')).not.toBeNull();
    expect(m.el.querySelector('[data-error-pedido]')).toBeNull();
  });

  it('404 core.no_existe: aviso en la pantalla y ningún panel vacío', async () => {
    const m = await montarEn({ id: 'ta-404' });
    m.ctl.expectOne(LISTA_MIAS).flush(pag([TAREA]));
    m.ctl.expectOne(PEND).flush(PENDIENTES);
    m.ctl
      .expectOne(DETALLE('ta-404'))
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'Not Found' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-pedido]')?.textContent?.trim()).toBeTruthy();
    expect(document.querySelector('.cdk-overlay-container [data-resumen]')).toBeNull();
  });

  it('sin permiso de CRM no se pide la tarea', async () => {
    const m = await montarEn({ id: 'ta-9' }, permisosCrm());
    m.ctl.expectNone(DETALLE('ta-9'));
  });

  it('ya en la pantalla, un aviso nuevo abre su panel, y el mismo aviso otra vez también', async () => {
    const m = await montarEn({});
    m.ctl.expectOne(LISTA_MIAS).flush(pag([TAREA]));
    m.ctl.expectOne(PEND).flush(PENDIENTES);
    await asentar(m.f);
    cambiarConsulta({ id: 'ta-7' });
    await asentar(m.f);
    m.ctl.expectOne(DETALLE('ta-7')).flush({ ...TAREA, id: 'ta-7' });
    await asentar(m.f);
    expect(capa().querySelector('[data-resumen]')).not.toBeNull();
    cambiarConsulta({});
    await asentar(m.f);
    cambiarConsulta({ id: 'ta-7' });
    await asentar(m.f);
    m.ctl.expectOne(DETALLE('ta-7')).flush({ ...TAREA, id: 'ta-7' });
    await asentar(m.f);
    expect(capa().querySelector('[data-resumen]')).not.toBeNull();
  });
});

describe('Panel de la tarea (IT-061; SPEC-CRM-001 §6.1, rutas 7 a 9; L27)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function abrir(permisos = permisosCrm(REGISTRAR)) {
    const m = await montar(permisos);
    await cargar(m);
    const { SuperposicionServicio } = await import('@ui');
    const { PanelDeTarea } = await import('./panel-tarea');
    TestBed.inject(SuperposicionServicio).abrirPanel(PanelDeTarea, {
      titulo: 'Tarea',
      datos: { tarea: TAREA },
    });
    await asentar(m.f);
    return m;
  }

  it('cerrar: cuerpo exacto con version y clave; sin resultado no sale nada', async () => {
    const m = await abrir();
    (capa().querySelector('[data-cerrar]') as HTMLElement | null)?.click();
    await asentar(m.f);
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${CRM}/tareas/ta-1/cerrar`);
    expect(capa().textContent).toContain('Escriba el resultado para cerrar la tarea.');
    const area = capa().querySelector('textarea');
    escribir(area, 'Compró dos piezas');
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${CRM}/tareas/ta-1/cerrar`);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({ resultado: 'Compró dos piezas', version: 3 });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('respuesta perdida: el envío se repite igual, con la misma clave, y no se edita mientras tanto', async () => {
    const m = await abrir();
    (capa().querySelector('[data-cerrar]') as HTMLElement | null)?.click();
    await asentar(m.f);
    escribir(capa().querySelector('textarea'), 'Compró dos piezas');
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    const primero = m.ctl.expectOne(`${CRM}/tareas/ta-1/cerrar`);
    const clave = primero.request.headers.get('Idempotency-Key');
    primero.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(capa().querySelector('textarea')?.disabled).toBe(true);
    boton(capa(), 'Repetir el envío')?.click();
    await asentar(m.f);
    const segundo = m.ctl.expectOne(`${CRM}/tareas/ta-1/cerrar`);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segundo.request.body).toEqual({ resultado: 'Compró dos piezas', version: 3 });
    segundo.flush({
      ...TAREA,
      estado: 'cerrada',
      vencimiento: null,
      resultado: 'Compró dos piezas',
      version: 4,
    });
    await asentar(m.f);
    m.ctl.match(PEND).forEach((p) => p.flush(PENDIENTES));
  });

  it('409 de versión: vuelve a leer, muestra lo que cambió y conserva lo escrito; no reenvía solo', async () => {
    const m = await abrir();
    (capa().querySelector('[data-cerrar]') as HTMLElement | null)?.click();
    await asentar(m.f);
    escribir(capa().querySelector('textarea'), 'Texto que no debe perderse');
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${CRM}/tareas/ta-1/cerrar`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflict' });
    await asentar(m.f);
    m.ctl
      .expectOne(`${CRM}/tareas/ta-1`)
      .flush({ ...TAREA, asunto: 'Asunto nuevo de otra persona', version: 4 });
    await asentar(m.f);
    expect(capa().textContent).toContain('Asunto nuevo de otra persona');
    expect(capa().querySelector('textarea')?.value).toBe('Texto que no debe perderse');
    m.ctl.expectNone(`${CRM}/tareas/ta-1/cerrar`);
  });

  it('corregir: sin cambios no manda nada y con cambios manda solo lo cambiado más la version; reasignar exige elegir', async () => {
    const m = await abrir();
    boton(capa(), 'Corregir')?.click();
    await asentar(m.f);
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${CRM}/tareas/ta-1`);
    boton(capa(), 'Corregir')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Asunto'), 'Otro asunto');
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${CRM}/tareas/ta-1`);
    expect(r.request.method).toBe('PUT');
    expect(r.request.body).toEqual({ asunto: 'Otro asunto', version: 3 });
    r.flush({ ...TAREA, asunto: 'Otro asunto', version: 4 });
    await asentar(m.f);
    m.ctl.match(PEND).forEach((p) => p.flush(PENDIENTES));
  });

  async function conflicto(m: Awaited<ReturnType<typeof abrir>>, url: string, vigente: object) {
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === url && r.method !== 'GET')
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflict' });
    await asentar(m.f);
    m.ctl.expectOne(`${CRM}/tareas/ta-1`).flush({ ...TAREA, version: 4, ...vigente });
    await asentar(m.f);
  }

  it('409 al corregir: lo no tocado toma lo vigente y no se envía (no revierte el cambio ajeno)', async () => {
    const m = await abrir();
    boton(capa(), 'Corregir')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Asunto'), 'Mi asunto');
    await conflicto(m, `${CRM}/tareas/ta-1`, { fechaCompromiso: '2027-01-15' });
    expect((campoPorEtiqueta(capa(), 'Fecha') as HTMLInputElement).value).toBe('2027-01-15');
    expect((campoPorEtiqueta(capa(), 'Asunto') as HTMLInputElement).value).toBe('Mi asunto');
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${CRM}/tareas/ta-1`);
    expect(r.request.body).toEqual({ asunto: 'Mi asunto', version: 4 });
    r.flush({ ...TAREA, asunto: 'Mi asunto', fechaCompromiso: '2027-01-15', version: 5 });
    await asentar(m.f);
    m.ctl.match(PEND).forEach((p) => p.flush(PENDIENTES));
  });

  it('409 al reasignar: se reenvía solo el responsable y «Corregir» ya parte de lo vigente', async () => {
    const m = await abrir();
    boton(capa(), 'Reasignar')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.url === `${CRM}/responsables`)
      .flush(pag([{ id: 'u-2', nombre: 'Marta Prueba' }]));
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), capa(), 'Nuevo responsable', 'Marta Prueba');
    await conflicto(m, `${CRM}/tareas/ta-1/reasignar`, {
      asunto: 'Asunto ajeno',
      fechaCompromiso: '2027-01-15',
    });
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${CRM}/tareas/ta-1/reasignar`);
    expect(r.request.body).toEqual({ responsableId: 'u-2', version: 4 });
    r.flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflict' });
    await asentar(m.f);
    m.ctl
      .expectOne(`${CRM}/tareas/ta-1`)
      .flush({ ...TAREA, asunto: 'Asunto ajeno', fechaCompromiso: '2027-01-15', version: 5 });
    await asentar(m.f);
    boton(capa(), 'Volver')?.click();
    await asentar(m.f);
    boton(capa(), 'Corregir')?.click();
    await asentar(m.f);
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${CRM}/tareas/ta-1`);
  });

  it('409 por tarea ya cerrada: el resultado escrito sigue a la vista y no se puede reenviar', async () => {
    const m = await abrir();
    (capa().querySelector('[data-cerrar]') as HTMLElement | null)?.click();
    await asentar(m.f);
    escribir(capa().querySelector('textarea'), 'Texto que no debe perderse');
    await conflicto(m, `${CRM}/tareas/ta-1/cerrar`, {
      estado: 'cerrada',
      vencimiento: null,
      resultado: 'Lo cerró otra persona',
    });
    expect(capa().querySelector('textarea')?.value).toBe('Texto que no debe perderse');
    expect(capa().textContent).toContain('lo que escribió no se guardó');
    expect(capa().textContent).toContain('Lo cerró otra persona');
    expect((boton(capa(), 'Guardar') as HTMLButtonElement).disabled).toBe(true);
    capa().querySelector('form')?.dispatchEvent(new Event('submit'));
    await asentar(m.f);
    m.ctl.expectNone(`${CRM}/tareas/ta-1/cerrar`);
  });

  it('reasignar sin elegir persona no manda nada', async () => {
    const m = await abrir();
    boton(capa(), 'Reasignar')?.click();
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === `${CRM}/responsables`).flush(pag([]));
    await asentar(m.f);
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${CRM}/tareas/ta-1/reasignar`);
    expect(capa().textContent).toContain('Elija quién la atenderá.');
  });

  it('con solo consulta no aparece ninguna acción de escribir', async () => {
    await abrir(permisosCrm(TODAS));
    expect(capa().querySelector('[data-cerrar]')).toBeNull();
    expect(boton(capa(), 'Corregir')).toBeNull();
    expect(boton(capa(), 'Reasignar')).toBeNull();
  });

  it('el texto escrito no queda en el almacenamiento del navegador ni en la dirección', async () => {
    const m = await abrir();
    (capa().querySelector('[data-cerrar]') as HTMLElement | null)?.click();
    await asentar(m.f);
    escribir(capa().querySelector('textarea'), 'frase-inconfundible-9271');
    await asentar(m.f);
    const volcado = JSON.stringify([
      ...Object.entries(localStorage),
      ...Object.entries(sessionStorage),
      location.href,
      TestBed.inject(Router).url,
    ]);
    expect(volcado).not.toContain('frase-inconfundible-9271');
    expect(contieneTexto(TestBed.inject(Router), 'frase-inconfundible-9271')).toBe(false);
  });
});
