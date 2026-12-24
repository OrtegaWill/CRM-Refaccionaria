import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import {
  API,
  asentar,
  configurar,
  limpiar,
  respuestaDeInicio,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { routes } from '../app.routes';
import { destinoAlternativo } from '../guardias/guardias';

// IT-061, parte 2 (SPEC-CRM-001 §6.1, puntos 10 y 11): rutas, guardias, inicio y bandera apagada.
const permisos = (...nombres: string[]) => nombres.map((permiso) => ({ permiso, limite: null }));
const REGISTRAR = 'crm.actividad.registrar';
const TODAS = 'crm.actividad.consultar_todas';

const CON_FUENTES = { fuentes: [{ tipo: 'ven.cotizacion', titulo: 'Cotizaciones' }] };

async function abrir(
  crm: boolean,
  lista: { permiso: string; limite: null }[],
  url: string,
  fuentes: 'si' | 'no' | 'falla' = 'si',
) {
  const ctl = configurar(routes, { banderas: { crm } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: lista });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  const pedidas: string[] = [];
  const atender = () =>
    ctl
      .match(() => true)
      .forEach((r) => {
        pedidas.push(r.request.url);
        if (!r.request.url.endsWith('/crm/seguimiento')) return;
        if (fuentes === 'falla') r.flush({}, { status: 500, statusText: 'x' });
        else
          r.flush({ ...(fuentes === 'si' ? CON_FUENTES : { fuentes: [] }), datos: [], total: 0 });
      });
  await h.navigateByUrl(url);
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
    atender();
  }
  // Con la máquina cargada (suite completa), la respuesta de las fuentes de «Por seguir» se pinta unas vueltas después:
  // se sigue atendiendo y asentando hasta que dos vueltas seguidas no traigan peticiones nuevas (como mucho 20).
  for (let i = 0, quietas = 0; i < 20 && quietas < 2; i++) {
    const antes = pedidas.length;
    await new Promise((r) => setTimeout(r, 10));
    atender();
    await asentar(h.fixture);
    quietas = pedidas.length === antes ? quietas + 1 : 0;
  }
  return { h, pedidas, el: h.fixture.nativeElement as HTMLElement, ctl, atender };
}

/** Pestañas a la vista (diseño 2026-12: las del prototipo, en su orden). */
const pestanas = (el: HTMLElement) =>
  Array.from(el.querySelectorAll('nav.subsecciones a')).map((a) => a.textContent?.trim());
/** Todas las subsecciones ofrecidas: las pestañas más las de «Más opciones» (se abre para verlas). */
async function ofrecidas(m: { el: HTMLElement; h: RouterTestingHarness }) {
  m.el.querySelector<HTMLButtonElement>('[data-mas-opciones]')?.click();
  await asentar(m.h.fixture);
  return Array.from(m.el.querySelectorAll('nav.subsecciones a'))
    .map((a) => a.textContent?.trim())
    .sort();
}

describe('Rutas de «Seguimiento» y el inicio (IT-061, parte 2)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('bandera apagada: el inicio es el tablero, sin «Mis pendientes» y sin peticiones a /crm', async () => {
    const m = await abrir(false, permisos(REGISTRAR), '/');
    // Diseño 2026-12: el inicio es el tablero del prototipo, no la pantalla de «elige una sección».
    expect(m.el.querySelector('app-tablero-de-inicio')).not.toBeNull();
    expect(m.el.querySelector('app-mis-pendientes')).toBeNull();
    expect(m.pedidas.filter((u) => u.includes('/crm'))).toEqual([]);
  });

  it('bandera apagada: /seguimiento no existe (no coincide ninguna ruta)', async () => {
    const m = await abrir(false, permisos(REGISTRAR), '/seguimiento').catch((e: Error) => e);
    expect(m).toBeInstanceOf(Error);
    expect((m as Error).message).toContain('Cannot match any routes');
  });

  it('bandera encendida y con permiso: el inicio trae «Mis pendientes»', async () => {
    const m = await abrir(true, permisos(REGISTRAR), '/');
    // Diseño 2026-12: el inicio es el tablero del prototipo, no la pantalla de «elige una sección».
    expect(m.el.querySelector('app-tablero-de-inicio')).not.toBeNull();
    expect(m.el.querySelector('app-mis-pendientes')).not.toBeNull();
    expect(m.pedidas.some((u) => u.endsWith('/crm/pendientes'))).toBe(true);
  });

  it('bandera encendida y sin permiso de CRM: el inicio no pinta el panel ni pide nada a /crm', async () => {
    const m = await abrir(true, permisos('ter.tercero.consultar'), '/');
    expect(m.el.querySelector('app-mis-pendientes section')).toBeNull();
    expect(m.pedidas.filter((u) => u.includes('/crm'))).toEqual([]);
  });

  it('/seguimiento entra a la primera subsección permitida: «Mis tareas»', async () => {
    const m = await abrir(true, permisos(REGISTRAR), '/seguimiento');
    expect(TestBed.inject(Router).url).toBe('/seguimiento/tareas');
    // «Por seguir» aparece cuando llegan sus fuentes; con la máquina cargada puede tardar unas vueltas más.
    for (let i = 0; i < 20 && pestanas(m.el).length < 2; i++) {
      await new Promise((r) => setTimeout(r, 10));
      m.atender();
      await asentar(m.h.fixture);
    }
    // Diseño 2026-12: «Por seguir» va primero, como en el prototipo; se sigue entrando a «Mis tareas».
    expect(pestanas(m.el)).toEqual(['Por seguir', 'Mis tareas']);
  });

  it('con consultar_todas aparecen «Equipo» e «Indicadores»; sin ella, su dirección vuelve a /seguimiento', async () => {
    const con = await abrir(true, permisos(REGISTRAR, TODAS), '/seguimiento');
    expect(pestanas(con.el)).toEqual(['Por seguir', 'Mis tareas', 'Embudo']);
    expect(await ofrecidas(con)).toEqual(
      ['Mis tareas', 'Por seguir', 'Embudo', 'Equipo', 'Indicadores'].sort(),
    );
  });

  const subsecciones = (el: HTMLElement) =>
    Array.from(el.querySelectorAll('nav.subsecciones a')).map((a) => a.textContent?.trim());

  it('IT-439: «Embudo» con administrar oportunidades', async () => {
    const o = await abrir(true, permisos(REGISTRAR, 'crm.oportunidad.administrar'), '/seguimiento');
    expect(subsecciones(o.el)).toEqual(['Por seguir', 'Mis tareas', 'Oportunidades', 'Embudo']);
    expect(await ofrecidas(o)).toEqual(
      ['Mis tareas', 'Por seguir', 'Prospectos', 'Oportunidades', 'Embudo', 'Segmentos'].sort(),
    );
  });

  it('IT-439: «Etapas» solo con crm.etapa.administrar', async () => {
    const e = await abrir(true, permisos(REGISTRAR, 'crm.etapa.administrar'), '/seguimiento');
    expect(subsecciones(e.el)).toEqual(['Por seguir', 'Mis tareas']);
    expect(await ofrecidas(e)).toEqual(['Etapas', 'Mis tareas', 'Por seguir']);
  });

  it('IT-439: sin crm.etapa.administrar, la dirección de «Etapas» vuelve a /seguimiento', async () => {
    await abrir(true, permisos(REGISTRAR), '/seguimiento/etapas');
    expect(TestBed.inject(Router).url).toBe('/seguimiento/tareas');
  });

  it('sin fuentes de seguimiento, «Por seguir» no aparece', async () => {
    const m = await abrir(true, permisos(REGISTRAR), '/seguimiento', 'no');
    expect(subsecciones(m.el)).toEqual(['Mis tareas']);
  });

  it('si la consulta de fuentes falla no se da por «no hay cotizaciones»', async () => {
    const m = await abrir(true, permisos(REGISTRAR), '/seguimiento', 'falla');
    expect(subsecciones(m.el)).toEqual(['Por seguir', 'Mis tareas']);
  });

  it('con la bandera apagada, quien no puede ver otra sección no es enviado a /seguimiento', () => {
    configurar(routes, { banderas: { crm: false } });
    const router = TestBed.inject(Router);
    const solo = permisos(REGISTRAR);
    const apagada = destinoAlternativo(solo, router, '', { banderas: { crm: false } });
    const encendida = destinoAlternativo(solo, router, '', { banderas: { crm: true } });
    expect(router.serializeUrl(apagada)).toBe('/');
    expect(router.serializeUrl(encendida)).toBe('/seguimiento');
  });

  it('sin consultar_todas, /seguimiento/equipo no se abre', async () => {
    await abrir(true, permisos(REGISTRAR), '/seguimiento/equipo');
    expect(TestBed.inject(Router).url).not.toContain('/equipo');
    expect(TestBed.inject(Router).url).toContain('/seguimiento');
  });

  it('sin ningún permiso de CRM no se entra a /seguimiento', async () => {
    await abrir(true, permisos('ter.tercero.consultar'), '/seguimiento');
    expect(TestBed.inject(Router).url).not.toContain('/seguimiento');
  });
});
