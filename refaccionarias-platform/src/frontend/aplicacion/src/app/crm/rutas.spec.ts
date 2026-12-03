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

// IT-061, parte 2 (SPEC-CRM-001 §6.1, puntos 10 y 11): rutas, guardias, inicio y bandera apagada.
const permisos = (...nombres: string[]) => nombres.map((permiso) => ({ permiso, limite: null }));
const REGISTRAR = 'crm.actividad.registrar';
const TODAS = 'crm.actividad.consultar_todas';

async function abrir(crm: boolean, lista: { permiso: string; limite: null }[], url: string) {
  const ctl = configurar(routes, { banderas: { crm } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: lista });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  const pedidas: string[] = [];
  const atender = () => ctl.match(() => true).forEach((r) => pedidas.push(r.request.url));
  await h.navigateByUrl(url);
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
    atender();
  }
  return { h, pedidas, el: h.fixture.nativeElement as HTMLElement, ctl };
}

describe('Rutas de «Seguimiento» y el inicio (IT-061, parte 2)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('bandera apagada: el inicio es la pantalla de siempre, sin «Mis pendientes» y sin peticiones a /crm', async () => {
    const m = await abrir(false, permisos(REGISTRAR), '/');
    expect(m.el.textContent).toContain('Elige una sección del menú');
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
    expect(m.el.textContent).toContain('Elige una sección del menú');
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
    const nombres = Array.from(m.el.querySelectorAll('nav.subsecciones a')).map((a) =>
      a.textContent?.trim(),
    );
    expect(nombres).toEqual(['Mis tareas', 'Cotizaciones']);
  });

  it('con consultar_todas aparecen «Equipo» e «Indicadores»; sin ella, su dirección vuelve a /seguimiento', async () => {
    const con = await abrir(true, permisos(REGISTRAR, TODAS), '/seguimiento');
    const nombres = Array.from(con.el.querySelectorAll('nav.subsecciones a')).map((a) =>
      a.textContent?.trim(),
    );
    expect(nombres).toEqual(['Mis tareas', 'Cotizaciones', 'Equipo', 'Indicadores']);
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
