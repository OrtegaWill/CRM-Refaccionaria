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
import {
  CRM,
  PENDIENTES,
  REGISTRAR,
  TAREA,
  configurarCrm,
  permisosCrm,
} from '../crm/ayudas-de-prueba';
import { Inicio } from './inicio';
import { rutaInicioCrm } from './rutas';

async function montar(permisos = permisosCrm(REGISTRAR)) {
  const ctl = configurarCrm({ titulo: 'Inicio' });
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Inicio);
  document.body.appendChild(f.nativeElement);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function conPanel() {
  const m = await montar();
  m.ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
  await asentar(m.f);
  (m.el.querySelector('[data-tarea]') as HTMLElement).click();
  await asentar(m.f);
  return m;
}

describe('Ruta del inicio (IT-150; IT-061)', () => {
  it('la ruta es el inicio exacto, con título', () => {
    expect(rutaInicioCrm.path).toBe('');
    expect(rutaInicioCrm.pathMatch).toBe('full');
    expect(rutaInicioCrm.data).toEqual({ titulo: 'Inicio' });
    expect(rutaInicioCrm.canMatch).toHaveLength(1);
  });
});

describe('Inicio con «Mis pendientes» (IT-150; IT-061, SPEC-CRM-001 §6.1, punto 10)', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-inicio').forEach((e) => e.remove());
  });

  it('pinta el tablero de inicio y debajo «Mis pendientes»', async () => {
    const m = await montar();
    m.ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
    await asentar(m.f);
    expect(m.el.querySelector('h1')?.textContent).toMatch(/^Buen(os|as) (días|tardes|noches)$/);
    // Diseño 2026-12: el inicio es el tablero del prototipo, no la pantalla de «elige una sección».
    expect(m.el.querySelector('app-tablero-de-inicio')).not.toBeNull();
    expect(m.el.textContent).toContain(TAREA.asunto);
  });

  it('axe: el inicio con «Mis pendientes» no tiene violaciones', async () => {
    const m = await montar();
    m.ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin permiso de CRM solo queda el inicio, sin consultar', async () => {
    const m = await montar(permisosCrm('ter.tercero.consultar'));
    expect(m.el.querySelector('h1')?.textContent).toMatch(/^Buen(os|as) (días|tardes|noches)$/);
    expect(m.el.querySelector('section[aria-labelledby="titulo-pendientes"]')).toBeNull();
    m.ctl.expectNone(`${CRM}/pendientes`);
  });

  it('abrir una tarea abre su panel; Escape lo cierra y vuelve a pedir', async () => {
    const m = await conPanel();
    expect(capa().querySelector('app-panel-tarea')?.textContent).toContain(TAREA.asunto);
    expect(await violacionesAxe(capa())).toEqual([]);
    capa()
      .querySelector('app-panel-tarea')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await asentar(m.f);
    expect(document.querySelector('app-panel-tarea')).toBeNull();
    m.ctl.expectOne(`${CRM}/pendientes`).flush(PENDIENTES);
  });

  it('al guardar un cambio en el panel se vuelven a pedir los pendientes', async () => {
    const m = await conPanel();
    (capa().querySelector('[data-cerrar]') as HTMLElement).click();
    await asentar(m.f);
    const area = capa().querySelector('textarea') ?? campoPorEtiqueta(capa(), 'Resultado');
    escribir(area, 'Confirmado');
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.method === 'POST' && r.url.startsWith(`${CRM}/tareas/ta-1`))
      .flush({ ...TAREA, estado: 'cerrada', vencimiento: null, version: 4 });
    await asentar(m.f);
    const pedidas = m.ctl.match(`${CRM}/pendientes`);
    expect(pedidas.length).toBeGreaterThan(0);
    pedidas.forEach((p) => {
      if (!p.cancelled) p.flush({ ...PENDIENTES, vencidas: 1 });
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-vencidas]')?.textContent).toBe('1');
    expect(document.querySelector('app-panel-tarea')).toBeNull();
  });

  it('tras un 409 en el panel, cerrar con Escape vuelve a pedir los pendientes', async () => {
    const m = await conPanel();
    (capa().querySelector('[data-cerrar]') as HTMLElement).click();
    await asentar(m.f);
    escribir(capa().querySelector('textarea'), 'Confirmado');
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne((r) => r.method === 'POST' && r.url.startsWith(`${CRM}/tareas/ta-1`))
      .flush({ codigo: 'crm.tarea.transicion_invalida' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl
      .expectOne(`${CRM}/tareas/ta-1`)
      .flush({ ...TAREA, estado: 'cerrada', vencimiento: null, version: 4 });
    await asentar(m.f);
    boton(capa(), 'Volver')?.click();
    await asentar(m.f);
    capa()
      .querySelector('app-panel-tarea')!
      .dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await asentar(m.f);
    expect(document.querySelector('app-panel-tarea')).toBeNull();
    m.ctl.expectOne(`${CRM}/pendientes`).flush({ ...PENDIENTES, vencidas: 1 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-vencidas]')?.textContent).toBe('1');
  });
});
