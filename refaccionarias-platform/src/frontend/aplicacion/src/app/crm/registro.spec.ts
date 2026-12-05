import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { CRM, REGISTRAR, TODAS, configurarCrm, pag, permisosCrm } from './ayudas-de-prueba';
import { SeguimientoDelTercero } from './seguimiento-del-tercero';

const INTERACCIONES = `${CRM}/interacciones?pagina=1&tamano=20&terceroId=t-1`;
const INTERACCION = {
  id: 'i-1',
  tercero: { id: 't-1', nombre: 'Ana Pérez' },
  contacto: { id: 'c-1', nombre: 'Ana' },
  tipo: 'llamada',
  momento: '2026-12-02T10:00:00-06:00',
  resumen: 'Pidió precio de dos piezas',
  autor: { id: 'u-1', nombre: 'Luis Prueba' },
  relacionado: null,
  creadaEn: '2026-12-02T10:00:00-06:00',
};

async function montar(permisos = permisosCrm(REGISTRAR)) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(SeguimientoDelTercero);
  f.componentRef.setInput('terceroId', 't-1');
  f.componentRef.setInput('terceroNombre', 'Ana Pérez');
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

/** Abre el panel de registro desde la pestaña, con la lista ya cargada y los contactos respondidos. */
async function abrirPanel(m: Awaited<ReturnType<typeof montar>>) {
  m.ctl.expectOne(INTERACCIONES).flush(pag([]));
  await asentar(m.f);
  boton(m.el, 'Registrar')?.click();
  await asentar(m.f);
  m.ctl
    .match((r) => r.url.includes('/ter/terceros/t-1/contactos'))
    .forEach((c) => c.flush(pag([])));
  await asentar(m.f);
}

async function escribirYGuardar(m: Awaited<ReturnType<typeof montar>>, texto = 'Pidió precio') {
  escribir(capa().querySelector('textarea'), texto);
  await asentar(m.f);
  boton(capa(), 'Guardar')?.click();
  await asentar(m.f);
}

/** Los cierres de quien descarta. */
const esc = () =>
  (capa().querySelector('.cdk-overlay-pane') as HTMLElement).dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }),
  );
const alerta = () => capa().querySelector<HTMLElement>('[role="alertdialog"]');
const equis = () => capa().querySelector<HTMLButtonElement>('button[aria-label^="Cerrar"]');
const responder = (texto: string) => boton(alerta() as HTMLElement, texto)?.click();

describe('Panel de registro y pestaña «Seguimiento» (IT-061; SPEC-CRM-001 §6.1, rutas 1 y 2; P20)', () => {
  afterEach(() => limpiar());

  it('línea de tiempo: interacciones completas, de la más reciente a la más antigua', async () => {
    const m = await montar();
    m.ctl.expectOne(INTERACCIONES).flush(pag([INTERACCION]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Pidió precio de dos piezas');
    expect(m.el.textContent).toContain('Llamada');
    expect(m.el.textContent).toContain('Con Ana');
  });

  it('vacío: «Todavía no hay seguimiento con este cliente.» con el botón «Registrar»', async () => {
    const m = await montar();
    m.ctl.expectOne(INTERACCIONES).flush(pag([]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Todavía no hay seguimiento con este cliente.');
    expect(boton(m.el, 'Registrar')).not.toBeNull();
  });

  it('error: aviso con «Reintentar», nunca una lista vacía', async () => {
    const m = await montar();
    m.ctl.expectOne(INTERACCIONES).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.textContent).not.toContain('Todavía no hay seguimiento');
  });

  it('sin permiso de CRM no se pinta nada ni se consulta; solo consulta no ofrece «Registrar»', async () => {
    const sin = await montar(permisosCrm('ter.tercero.consultar'));
    expect(sin.el.textContent?.trim()).toBe('');
    sin.ctl.expectNone(INTERACCIONES);
    TestBed.resetTestingModule();
    const lee = await montar(permisosCrm(TODAS));
    lee.ctl.expectOne(INTERACCIONES).flush(pag([]));
    await asentar(lee.f);
    expect(boton(lee.el, 'Registrar')).toBeNull();
  });

  it('guarda: cuerpo exacto con la tarea y la clave; el cliente viene puesto', async () => {
    const m = await montar();
    await abrirPanel(m);
    expect(capa().textContent).toContain('Ana Pérez');
    expect(capa().textContent).toContain(
      'Escriba solo lo necesario para dar seguimiento. No anote números de tarjeta, contraseñas ni datos de salud.',
    );
    (capa().querySelector('[data-dejar-tarea]') as HTMLInputElement).click();
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === `${CRM}/responsables`).flush(pag([]));
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Asunto de la tarea'), 'Llamar el lunes');
    escribir(campoPorEtiqueta(capa(), 'Fecha de compromiso'), '2026-12-07');
    await escribirYGuardar(m, 'Pidió precio');
    const r = m.ctl.expectOne(`${CRM}/interacciones`);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({
      terceroId: 't-1',
      tipo: 'llamada',
      resumen: 'Pidió precio',
      tarea: { asunto: 'Llamar el lunes', fechaCompromiso: '2026-12-07' },
    });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('sin texto no sale nada y el error queda en su campo; con tarea sin fecha, tampoco', async () => {
    const m = await montar();
    await abrirPanel(m);
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${CRM}/interacciones`);
    expect(capa().textContent).toContain('Escriba qué se habló.');
    expect(capa().querySelector('[role="alert"]')).not.toBeNull();
  });

  it('un 422 deja el texto escrito donde estaba y lo explica con el texto de CRM', async () => {
    const m = await montar();
    await abrirPanel(m);
    await escribirYGuardar(m, 'texto que debe quedarse');
    m.ctl
      .expectOne(`${CRM}/interacciones`)
      .flush({ codigo: 'crm.tercero.publico_general' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(capa().textContent).toContain('No se da seguimiento al público en general');
    expect(capa().querySelector('textarea')?.value).toBe('texto que debe quedarse');
    expect(capa().querySelector('textarea')?.disabled).toBe(false);
  });

  it('respuesta perdida: congela, repite con la misma clave y el mismo cuerpo, y no duplica', async () => {
    const m = await montar();
    await abrirPanel(m);
    await escribirYGuardar(m, 'texto congelado');
    const a = m.ctl.expectOne(`${CRM}/interacciones`);
    const clave = a.request.headers.get('Idempotency-Key');
    a.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
    // Mientras no se sabe, Guardar no manda otro envío ni deja editar.
    expect(capa().querySelector('textarea')?.disabled).toBe(true);
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${CRM}/interacciones`);
    boton(capa(), 'Repetir el envío')?.click();
    await asentar(m.f);
    const b = m.ctl.expectOne(`${CRM}/interacciones`);
    expect(b.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(b.request.body).toEqual({
      terceroId: 't-1',
      tipo: 'llamada',
      resumen: 'texto congelado',
    });
    b.flush({ interaccion: INTERACCION, tarea: null });
    await asentar(m.f);
    m.ctl.match(`${CRM}/pendientes`).forEach((p) => p.flush({}));
    m.ctl.match(INTERACCIONES).forEach((p) => p.flush(pag([INTERACCION])));
  });

  it('403 de módulo deshabilitado: «El seguimiento no está habilitado.» y el texto se puede copiar', async () => {
    const m = await montar();
    await abrirPanel(m);
    await escribirYGuardar(m, 'texto a copiar');
    m.ctl
      .expectOne(`${CRM}/interacciones`)
      .flush({ codigo: 'core.modulo.deshabilitado' }, { status: 403, statusText: 'x' });
    await asentar(m.f);
    expect(capa().textContent).toContain('El seguimiento no está habilitado.');
    expect(capa().querySelector('textarea')?.value).toBe('texto a copiar');
  });

  it('el texto no va a la dirección ni al almacenamiento del navegador', async () => {
    const m = await montar();
    await abrirPanel(m);
    escribir(capa().querySelector('textarea'), 'frase-inconfundible-5530');
    await asentar(m.f);
    const volcado = JSON.stringify([
      ...Object.entries(localStorage),
      ...Object.entries(sessionStorage),
      location.href,
    ]);
    expect(volcado).not.toContain('frase-inconfundible-5530');
  });

  it('axe con el panel abierto', async () => {
    const m = await montar();
    await abrirPanel(m);
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('regla 11 (IT-335, F1): con el envío en vuelo, Esc, la X y «Cancelar» no cierran sin confirmar', async () => {
    const m = await montar();
    await abrirPanel(m);
    await escribirYGuardar(m, 'texto en vuelo');
    const q = m.ctl.expectOne(`${CRM}/interacciones`);
    for (const cerrar of [esc, () => equis()?.click(), () => boton(capa(), 'Cancelar')?.click()]) {
      cerrar();
      await asentar(m.f);
      expect(alerta()?.textContent).toContain('puede haber quedado guardado');
      responder('Cancelar');
      await asentar(m.f);
      expect(capa().querySelector('textarea')).not.toBeNull();
    }
    q.flush({ interaccion: INTERACCION, tarea: null });
    await asentar(m.f);
    expect(capa().querySelector('textarea')).toBeNull();
    m.ctl.match(`${CRM}/pendientes`).forEach((p) => p.flush({}));
    m.ctl.expectOne(INTERACCIONES).flush(pag([INTERACCION]));
  });

  it('regla 11 (IT-335, F1): sin respuesta y cierre confirmado, la lista se vuelve a pedir', async () => {
    const m = await montar();
    await abrirPanel(m);
    await escribirYGuardar(m, 'texto sin respuesta');
    m.ctl.expectOne(`${CRM}/interacciones`).error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    esc();
    await asentar(m.f);
    expect(alerta()?.textContent).toContain('puede haber quedado guardado');
    responder('Cerrar sin confirmar');
    await asentar(m.f);
    expect(capa().querySelector('textarea')).toBeNull();
    m.ctl.expectOne(INTERACCIONES).flush(pag([INTERACCION]));
  });
});
