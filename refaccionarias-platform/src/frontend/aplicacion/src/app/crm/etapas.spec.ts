import { FilasServicio } from '@ui/pesados';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  componenteDe,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { CRM, REGISTRAR, configurarCrm, pag, permisosCrm } from './ayudas-de-prueba';
import { Etapas } from './etapas';

// IT-439 (PC2; SPEC-CRM-002 §4 y §9; US-CRM-013). Literales copiados de `Etapas.cs`, `RutasDeCrm.cs` y `ErroresCrm.cs`
// (no de los tipos de la aplicación, L4). Datos ficticios.
const ADMINISTRAR = 'crm.etapa.administrar';
const LISTA = `${CRM}/etapas?pagina=1&tamano=50`;
/** La ficha relee todas las etapas para hallar la suya, esté en la página que esté. */
const TODAS = `${CRM}/etapas?pagina=1&tamano=100`;
const ALTA = `${CRM}/etapas`;
const CAMBIO = `${CRM}/etapas/e-1`;
const ETAPA = {
  id: 'e-1',
  nombre: 'Contacto',
  orden: 1,
  probabilidadBase: 10,
  tipo: 'abierta',
  activa: true,
  version: 3,
};
const GANADA = { ...ETAPA, id: 'e-9', nombre: 'Cerrada', orden: 9, tipo: 'ganada', activa: false };

async function montar(permisos = permisosCrm(ADMINISTRAR), datos: object[] = [ETAPA, GANADA]) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Etapas);
  f.detectChanges();
  await asentar(f);
  if (permisos.some((p) => p.permiso === ADMINISTRAR)) {
    ctl.expectOne(LISTA).flush(pag(datos));
    await asentar(f);
  }
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
}
type M = Awaited<ReturnType<typeof montar>>;
const ficha = async (m: M, e: object = ETAPA) => {
  void componenteDe<{ abrir(e: object): Promise<void> }>(m.el).abrir(e);
  await m.esperar();
};
const guardar = () => (capa().querySelector('button[type="submit"]') as HTMLElement).click();

describe('Etapas (IT-439; SPEC-CRM-002 §4 y §9; US-CRM-013)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista todas, activas y desactivadas, con tipo y estado en texto', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Contacto');
    expect(t).toContain('Abierta');
    expect(t).toContain('Activa');
    expect(t).toContain('Cerrada');
    expect(t).toContain('Ganada');
    expect(t).toContain('Desactivada');
  });

  it('vacío: «Aún no hay etapas.»', async () => {
    const m = await montar(permisosCrm(ADMINISTRAR), []);
    expect(m.el.textContent).toContain('Aún no hay etapas.');
  });

  it('error del servidor: aviso con reintento, nunca lista vacía', async () => {
    const ctl = configurarCrm();
    await conSesion(ctl, permisosCrm(ADMINISTRAR));
    const f = TestBed.createComponent(Etapas);
    f.detectChanges();
    await asentar(f);
    ctl.expectOne(LISTA).flush({ codigo: 'core.error' }, { status: 500, statusText: 'Error' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.querySelector('ui-tabla')).toBeNull();
    (el.querySelector('[data-reintentar]') as HTMLElement).click();
    await asentar(f);
    ctl.expectOne(LISTA).flush(pag([ETAPA]));
  });

  it('CP-PC2-04: sin crm.etapa.administrar no hay acciones ni se pide nada', async () => {
    const m = await montar(permisosCrm(REGISTRAR));
    m.ctl.expectNone(LISTA);
    expect(m.el.querySelector('[data-nueva]')).toBeNull();
    expect(m.el.textContent).toContain('No tienes permiso para administrar las etapas');
  });

  it('CP-PC2-02: alta con el cuerpo exacto y su Idempotency-Key; relee la lista', async () => {
    const m = await montar();
    (m.el.querySelector('[data-nueva]') as HTMLElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(capa(), 'Nombre'), '  Cotizada ');
    escribir(campoPorEtiqueta(capa(), 'Orden'), '2');
    escribir(campoPorEtiqueta(capa(), 'Probabilidad base'), '40');
    await elegirOpcion(m.esperar, capa(), 'Tipo', 'Abierta');
    guardar();
    await m.esperar();
    const r = m.ctl.expectOne(ALTA);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({
      nombre: 'Cotizada',
      orden: 2,
      probabilidadBase: 40,
      tipo: 'abierta',
    });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush({ ...ETAPA, id: 'e-2', nombre: 'Cotizada' }, { status: 201, statusText: 'Created' });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pag([ETAPA]));
  });

  it('CP-PC2-02: con coma, fuera de rango, sin nombre o sin tipo no sale nada', async () => {
    const m = await montar();
    (m.el.querySelector('[data-nueva]') as HTMLElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(capa(), 'Orden'), '1,5');
    escribir(campoPorEtiqueta(capa(), 'Probabilidad base'), '101');
    guardar();
    await m.esperar();
    m.ctl.expectNone(ALTA);
    const t = capa().textContent ?? '';
    for (const e of ['Escriba el nombre.', 'sin comas', 'entero de 0 a 100', 'Elija el tipo'])
      expect(t).toContain(e);
  });

  it('CP-PC2-02: respuesta perdida, se repite con la misma clave y un solo alta', async () => {
    const m = await montar();
    (m.el.querySelector('[data-nueva]') as HTMLElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Cotizada');
    escribir(campoPorEtiqueta(capa(), 'Orden'), '2');
    escribir(campoPorEtiqueta(capa(), 'Probabilidad base'), '40');
    await elegirOpcion(m.esperar, capa(), 'Tipo', 'Abierta');
    guardar();
    await m.esperar();
    const primero = m.ctl.expectOne(ALTA);
    const clave = primero.request.headers.get('Idempotency-Key');
    primero.error(new ProgressEvent('error'), { status: 0 });
    await m.esperar();
    expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
    boton(capa(), 'Repetir el envío')?.click();
    await m.esperar();
    const segundo = m.ctl.expectOne(ALTA);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
    segundo.flush({ ...ETAPA, id: 'e-2' }, { status: 201, statusText: 'Created' });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pag([ETAPA]));
  });

  it('CP-PC2-03: corregir manda solo lo cambiado y la versión', async () => {
    const m = await montar();
    await ficha(m);
    escribir(campoPorEtiqueta(capa(), 'Probabilidad base'), '25');
    guardar();
    await m.esperar();
    const r = m.ctl.expectOne(CAMBIO);
    expect(r.request.method).toBe('PUT');
    expect(r.request.body).toEqual({ version: 3, probabilidadBase: 25 });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush({ ...ETAPA, probabilidadBase: 25, version: 4 });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pag([ETAPA]));
  });

  it('CP-PC2-03: desactivar manda activa=false y el 422 en_uso se muestra en su lugar', async () => {
    const m = await montar();
    await ficha(m);
    await elegirOpcion(m.esperar, capa(), 'Estado', 'Desactivada');
    guardar();
    await m.esperar();
    const r = m.ctl.expectOne(CAMBIO);
    expect(r.request.body).toEqual({ version: 3, activa: false });
    r.flush({ codigo: 'crm.etapa.en_uso' }, { status: 422, statusText: 'Unprocessable' });
    await m.esperar();
    expect(capa().querySelector('[data-error]')?.textContent).toContain(
      'La etapa tiene oportunidades abiertas y no se puede desactivar.',
    );
    expect(capa().querySelector('form')).not.toBeNull();
  });

  it('CP-PC2-03: un 409 de versión relee, muestra lo vigente y no reenvía', async () => {
    const m = await montar();
    await ficha(m);
    escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Mi nombre');
    guardar();
    await m.esperar();
    m.ctl
      .expectOne(CAMBIO)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflict' });
    await m.esperar();
    m.ctl.expectOne(TODAS).flush(pag([{ ...ETAPA, nombre: 'Nombre vigente', version: 4 }]));
    await m.esperar();
    expect(capa().querySelector('[data-releida]')).not.toBeNull();
    expect(campoPorEtiqueta(capa(), 'Nombre')?.value).toBe('Nombre vigente');
    m.ctl.expectNone(CAMBIO);
    // Al guardar de nuevo va con la versión vigente.
    escribir(campoPorEtiqueta(capa(), 'Orden'), '5');
    guardar();
    await m.esperar();
    expect(m.ctl.expectOne(CAMBIO).request.body).toEqual({ version: 4, orden: 5 });
  });

  it('el tipo no se cambia al corregir; axe con el panel abierto', async () => {
    const m = await montar();
    await ficha(m);
    expect(capa().querySelector('[data-tipo]')?.textContent).toContain('Abierta');
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('IT-514: el tamaño de página sale del interruptor «Ver 50 filas»: ajustado pide lo que cabe, encendido 50', async () => {
    const m = await montar();
    TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
    const el = m.f.nativeElement as HTMLElement;
    expect(el.querySelector('ui-interruptor-filas [data-ver-50]')).not.toBeNull();
    TestBed.inject(FilasServicio).ajustarA(38 + 13 * 36);
    m.f.detectChanges();
    m.ctl
      .expectOne(`${CRM}/etapas?pagina=1&tamano=13`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
    (el.querySelector('[data-ver-50]') as HTMLInputElement).click();
    m.f.detectChanges();
    m.ctl
      .expectOne(`${CRM}/etapas?pagina=1&tamano=50`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
  });
});

describe('IT-810: el foco vuelve a quien abrió el panel aunque la lista se relea', () => {
  // Solo tiempos: el vi.waitFor del foco (10 s) debe caber en el tope de la prueba.
  vi.setConfig({ testTimeout: 20000 });
  afterEach(() => limpiar());
  const pulsarEsc = () =>
    (document.activeElement ?? document.body).dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );

  it('IT-810 abrir una etapa desde la tabla (Enter): con la relectura en vuelo la tabla tiene el foco', async () => {
    const m = await montar();
    const tabla = m.el.querySelector('[role="grid"]') as HTMLElement;
    tabla.focus();
    tabla.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await asentar(m.f);
    expect(document.querySelector('.ui-panel-lateral'), 'Enter no abrió la etapa').not.toBeNull();
    pulsarEsc();
    await asentar(m.f);
    const relectura = m.ctl.expectOne(LISTA);
    expect(tabla.isConnected).toBe(true);
    // El CDK devuelve el foco al cerrar el panel; en Windows tarda más: se espera por el estado.
    await vi.waitFor(
      () =>
        expect(
          document.activeElement,
          'con la relectura en vuelo, el foco no está en la tabla',
        ).toBe(tabla),
      { timeout: 10000 },
    );
    relectura.flush(pag([ETAPA, GANADA]));
    await asentar(m.f);
    expect(document.activeElement, 'tras la relectura, el foco no está en la tabla').toBe(tabla);
    m.ctl.verify();
  });
});

describe('IT-810 (b): al cambiar de página, la tabla queda sin las filas anteriores mientras carga', () => {
  afterEach(() => limpiar());
  it('IT-810 (b) etapas: otra página pide su consulta y las filas anteriores no se quedan', async () => {
    const m = await montar();
    expect(m.el.querySelectorAll('[role="row"]')).toHaveLength(3);
    (m.f.componentInstance as unknown as { irA(n: number): void }).irA(2);
    await asentar(m.f);
    const pedida = m.ctl.expectOne(`${CRM}/etapas?pagina=2&tamano=50`);
    expect(
      m.el.querySelectorAll('[role="row"]'),
      'con otra página en vuelo, las filas anteriores siguen',
    ).toHaveLength(1);
    pedida.flush(pag([]));
    await asentar(m.f);
    m.ctl.verify();
  });
});
