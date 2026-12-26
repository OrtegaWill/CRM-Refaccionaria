import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  capa,
  conSesion,
  escribir,
  campoPorEtiqueta,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { Cotizaciones } from './cotizaciones';
import { CRM, FILA, REGISTRAR, TODAS, configurarCrm, pag, permisosCrm } from './ayudas-de-prueba';

const URL1 = `${CRM}/seguimiento?pagina=1&tamano=50&vista=abiertos`;
const respuesta = (datos: object[]) => ({
  fuentes: [{ tipo: 'ven.cotizacion', titulo: 'Cotizaciones' }],
  tipo: 'ven.cotizacion',
  vista: 'abiertos',
  datos,
  pagina: 1,
  tamano: 50,
  total: datos.length,
});

async function montar(permisos = permisosCrm(REGISTRAR), entorno = {}, consulta = {}) {
  const ctl = configurarCrm({}, entorno, consulta);
  await conSesion(ctl, permisos);
  const navegar = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  const f = TestBed.createComponent(Cotizaciones);
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, navegar };
}

describe('Cotizaciones de seguimiento (IT-061; SPEC-CRM-001 §6.1, ruta 12; P20)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista con «Sin seguimiento» cuando no hay interacción y la insignia «Por vencer» del servidor', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('COT-000009');
    expect(m.el.textContent).toContain('Sin seguimiento');
    expect(m.el.textContent).toContain('Por vencer');
    expect(m.el.textContent).toContain('04/12/2026');
  });

  it('IT-870: «Todos» en «Vista de documentos» pide vista=todos; abre como siempre en Abiertos', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(m.f);
    const opcion = (grupo: string, t: string) =>
      Array.from(m.el.querySelectorAll<HTMLElement>(`[aria-label="${grupo}"] [role="radio"]`)).find(
        (r) => (r.textContent ?? '').trim().startsWith(t),
      );
    expect(opcion('Vista de documentos', 'Abiertos')?.getAttribute('aria-checked')).toBe('true');
    opcion('Vista de documentos', 'Todos')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${CRM}/seguimiento?pagina=1&tamano=50&tipo=ven.cotizacion&vista=todos`)
      .flush(respuesta([]));
    await asentar(m.f);
  });

  it('muestra el último seguimiento y la tarea abierta de otra persona', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(
      respuesta([
        {
          ...FILA,
          ultimaInteraccion: {
            id: 'i-1',
            tipo: 'visita',
            momento: '2026-12-02T10:00:00-06:00',
            autor: { id: 'u-2', nombre: 'Marta Prueba' },
          },
          tareaAbierta: {
            id: 'ta-1',
            asunto: 'Llamar el lunes',
            fechaCompromiso: '2026-12-07',
            vencimiento: 'aTiempo',
          },
        },
      ]),
    );
    await asentar(m.f);
    expect(m.el.textContent).toContain('Visita');
    expect(m.el.textContent).toContain('Marta Prueba');
    expect(m.el.textContent).toContain('Llamar el lunes');
  });

  it('sin fuentes no es un error: lista vacía con el texto del vacío', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush({
      fuentes: [],
      tipo: null,
      vista: 'abiertos',
      datos: [],
      pagina: 1,
      tamano: 50,
      total: 0,
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).toBeNull();
    expect(m.el.textContent).toContain('No hay nada por seguir.');
  });

  it('error: aviso con «Reintentar»; no se pinta como lista vacía', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.textContent).not.toContain('No hay nada por seguir');
  });

  it('CRM deshabilitado en pantalla abierta: «El seguimiento no está habilitado.»', async () => {
    const m = await montar();
    m.ctl
      .expectOne(URL1)
      .flush({ codigo: 'core.modulo.deshabilitado' }, { status: 403, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.textContent).toContain('El seguimiento no está habilitado.');
  });

  it('sin permiso de CRM no se consulta nada', async () => {
    const m = await montar(permisosCrm('ter.tercero.consultar'));
    expect(m.el.textContent).toContain('No tienes permiso para ver el seguimiento');
    m.ctl.expectNone(URL1);
  });

  it('«Abrir cotización» solo con la bandera `cotizaciones`, y navega con el id', async () => {
    const sin = await montar();
    sin.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(sin.f);
    expect(boton(sin.el, 'Abrir cotización')).toBeNull();
    TestBed.resetTestingModule();
    const con = await montar(permisosCrm(REGISTRAR), { banderas: { cotizaciones: true } });
    con.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(con.f);
    boton(con.el, 'Abrir cotización')?.click();
    expect(con.navegar).toHaveBeenCalledWith(['/ventas/cotizaciones'], {
      queryParams: { id: 'c-9' },
    });
  });

  it('con consultar_todas aparece el filtro de responsable; sin ella no, ni se piden responsables', async () => {
    const solo = await montar();
    solo.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(solo.f);
    solo.ctl.expectNone((r) => r.url === `${CRM}/responsables`);
    expect(solo.el.textContent).not.toContain('Responsable');
    TestBed.resetTestingModule();
    const todo = await montar(permisosCrm(REGISTRAR, TODAS));
    todo.ctl.expectOne(URL1).flush(respuesta([FILA]));
    todo.ctl
      .expectOne(`${CRM}/responsables?pagina=1&tamano=20`)
      .flush(pag([{ id: 'u-1', nombre: 'Luis Prueba' }], 150));
    await asentar(todo.f);
    expect(todo.el.textContent).toContain('Responsable');
    // El responsable que no está en la primera página se busca en el servidor; diseño 2026-12: escribiendo en el combo.
    const caja = todo.el.querySelector(
      'app-selector-responsable input[role="combobox"]',
    ) as HTMLInputElement;
    caja.focus();
    escribir(caja, 'Zoe');
    await new Promise((r) => setTimeout(r, 400));
    await asentar(todo.f);
    const busquedas = todo.ctl.match((r) => r.url === `${CRM}/responsables`);
    expect(busquedas.at(-1)?.request.params.get('q')).toBe('Zoe');
  });

  it('diseño 2026-12: el responsable es un solo combo y puede volver a «Todos»', async () => {
    const m = await montar(permisosCrm(REGISTRAR, TODAS));
    m.ctl.expectOne(URL1).flush(respuesta([FILA]));
    m.ctl
      .expectOne(`${CRM}/responsables?pagina=1&tamano=20`)
      .flush(pag([{ id: 'u-1', nombre: 'Luis Prueba' }]));
    await asentar(m.f);
    expect(m.el.querySelector('app-selector-responsable ui-busqueda')).toBeNull();
    await elegirOpcion(() => asentar(m.f), m.el, 'Responsable', 'Luis Prueba');
    const con = m.ctl.expectOne((r) => r.url === `${CRM}/seguimiento`);
    expect(con.request.params.get('responsableId')).toBe('u-1');
    con.flush(respuesta([FILA]));
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Responsable', 'Todos');
    const sin = m.ctl.expectOne((r) => r.url === `${CRM}/seguimiento`);
    expect(sin.request.params.has('responsableId')).toBe(false);
    sin.flush(respuesta([FILA]));
  });

  it('solo con consultar_todas (sin registrar) no hay selector de responsable ni se piden responsables (IT-078; BR-CORE-003)', async () => {
    const m = await montar(permisosCrm(TODAS));
    m.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(m.f);
    expect(m.el.querySelector('app-selector-responsable')).toBeNull();
    m.ctl.expectNone((r) => r.url === `${CRM}/responsables`);
  });

  it('la columna de acciones es la más ancha: caben «Registrar seguimiento» y «Abrir cotización» (IT-078)', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(m.f);
    const plantilla = m.el
      .querySelector<HTMLElement>('[role="grid"]')
      ?.style.getPropertyValue('--plantilla');
    const pesos = [...(plantilla ?? '').matchAll(/ (\d+)fr\)/g)].map((x) => Number(x[1]));
    // Folio, cliente, importe, vigencia, último seguimiento, tarea y acciones. A 1280 px, 5 de 14 dan unos 330 px.
    expect(pesos).toEqual([3, 2, 1, 1, 2, 2, 5]);
  });

  it('«Registrar seguimiento» abre el panel con el cliente y el folio puestos; con solo consulta no hay botón', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(m.f);
    boton(m.el, 'Registrar seguimiento')?.click();
    await asentar(m.f);
    expect(capa().textContent).toContain('Ana Pérez');
    expect(capa().textContent).toContain('COT-000009');
    m.ctl.match((r) => r.url.includes('/contactos')).forEach((c) => c.flush(pag([])));
    TestBed.resetTestingModule();
    const lee = await montar(permisosCrm(TODAS));
    lee.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(lee.f);
    expect(boton(lee.el, 'Registrar seguimiento')).toBeNull();
  });

  it('respuestas fuera de orden: la vieja no pisa a la nueva', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(m.f);
    const radio = (t: string) =>
      Array.from(m.el.querySelectorAll<HTMLElement>('[role="radio"]')).find((r) =>
        (r.textContent ?? '').includes(t),
      );
    radio('Por vencer')?.click();
    await asentar(m.f);
    radio('Vencidos')?.click();
    await asentar(m.f);
    const vieja = m.ctl.expectOne(
      `${CRM}/seguimiento?pagina=1&tamano=50&tipo=ven.cotizacion&vista=porVencer`,
    );
    const nueva = m.ctl.expectOne(
      `${CRM}/seguimiento?pagina=1&tamano=50&tipo=ven.cotizacion&vista=vencidos`,
    );
    nueva.flush(respuesta([{ ...FILA, id: 'c-nueva', folio: 'COT-NUEVA' }]));
    await asentar(m.f);
    vieja.flush(respuesta([{ ...FILA, id: 'c-vieja', folio: 'COT-VIEJA' }]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('COT-NUEVA');
    expect(m.el.textContent).not.toContain('COT-VIEJA');
  });

  it('US-CRM-004, CP-CRM-51: desde un presupuesto rechazado se crea la tarea con el cliente y el documento; no hay «Abrir cotización»', async () => {
    const m = await montar(permisosCrm(REGISTRAR), { banderas: { cotizaciones: true } });
    m.ctl.expectOne(URL1).flush({
      ...respuesta([
        {
          ...FILA,
          tipo: 'tal.presupuesto',
          id: 'p-1',
          folio: 'S101 v1',
          estado: 'rechazada',
          porVencer: false,
        },
      ]),
      fuentes: [{ tipo: 'tal.presupuesto', titulo: 'Presupuestos de taller' }],
      tipo: 'tal.presupuesto',
    });
    await asentar(m.f);
    expect(m.el.querySelector('h2')?.textContent).toContain('Presupuestos de taller');
    expect(m.el.textContent).toContain('Rechazada');
    expect(boton(m.el, 'Abrir cotización')).toBeNull();
    expect(boton(m.el, 'Registrar seguimiento')).not.toBeNull();
    boton(m.el, 'Crear tarea')?.click();
    await asentar(m.f);
    expect(capa().textContent).toContain('Ana Pérez');
    expect(capa().textContent).toContain('S101 v1');
    expect(capa().querySelector('app-selector-tercero')).toBeNull();
    m.ctl.match((r) => r.url === `${CRM}/responsables`).forEach((c) => c.flush(pag([])));
    escribir(campoPorEtiqueta(capa(), 'Asunto de la tarea'), 'Recuperar la venta');
    escribir(campoPorEtiqueta(capa(), 'Fecha de compromiso'), '2026-12-07');
    capa().querySelector<HTMLButtonElement>('button[type="submit"]')?.click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${CRM}/tareas`);
    expect(r.request.body).toEqual({
      terceroId: 't-1',
      relacionado: { tipo: 'tal.presupuesto', id: 'p-1' },
      asunto: 'Recuperar la venta',
      fechaCompromiso: '2026-12-07',
    });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('lo que no vence (recomendaciones) no lleva la columna «Vigencia»; el vacío nombra la fuente', async () => {
    const m = await montar();
    const recomendados = {
      fuentes: [{ tipo: 'tal.recomendacion', titulo: 'Trabajos recomendados' }],
      tipo: 'tal.recomendacion',
    };
    m.ctl.expectOne(URL1).flush({
      ...respuesta([
        {
          ...FILA,
          tipo: 'tal.recomendacion',
          id: 'h-1',
          folio: 'S101 h1',
          vigenteHasta: null,
          estado: 'pendiente',
          porVencer: false,
        },
      ]),
      ...recomendados,
    });
    await asentar(m.f);
    expect(m.el.textContent).toContain('S101 h1');
    expect(m.el.textContent).not.toContain('Vigencia');
    expect(await violacionesAxe(m.el)).toEqual([]);
    TestBed.resetTestingModule();
    const vacio = await montar();
    vacio.ctl.expectOne(URL1).flush({ ...respuesta([]), ...recomendados });
    await asentar(vacio.f);
    expect(vacio.el.textContent).toContain('No hay nada por seguir en «Trabajos recomendados».');
  });

  it('IT-580: con `?tipo=` abre esa fuente y no la primera', async () => {
    const m = await montar(permisosCrm(REGISTRAR), {}, { tipo: 'ven.cotizacion' });
    m.ctl
      .expectOne(`${CRM}/seguimiento?pagina=1&tamano=50&tipo=ven.cotizacion&vista=abiertos`)
      .flush({
        ...respuesta([FILA]),
        fuentes: [
          { tipo: 'tal.presupuesto', titulo: 'Presupuestos de taller' },
          { tipo: 'ven.cotizacion', titulo: 'Cotizaciones' },
        ],
      });
    await asentar(m.f);
    expect(m.el.querySelector('h2')?.textContent).toContain('Cotizaciones');
  });

  it('DEC-320 a: el combo «Documento» lleva «Todos», pide tipo=todos y cada fila dice su documento', async () => {
    const dos = [
      { tipo: 'tal.presupuesto', titulo: 'Presupuestos de taller' },
      { tipo: 'ven.cotizacion', titulo: 'Cotizaciones' },
    ];
    const m = await montar();
    m.ctl.expectOne(URL1).flush({ ...respuesta([FILA]), fuentes: dos, tipo: 'tal.presupuesto' });
    await asentar(m.f);
    expect(m.el.querySelector('ui-tabla')?.textContent).not.toContain('Documento');
    await elegirOpcion(() => asentar(m.f), m.el, 'Documento', 'Todos');
    const r = m.ctl.expectOne(`${CRM}/seguimiento?pagina=1&tamano=50&tipo=todos&vista=abiertos`);
    r.flush({
      ...respuesta([FILA, { ...FILA, id: 'p-9', tipo: 'tal.presupuesto', folio: 'P-9' }]),
      fuentes: dos,
      tipo: 'todos',
    });
    await asentar(m.f);
    const texto = m.el.querySelector('ui-tabla')?.textContent ?? '';
    expect(texto).toContain('Documento');
    expect(texto).toContain('Cotizaciones');
    expect(texto).toContain('Presupuestos de taller');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('axe', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(respuesta([FILA]));
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
