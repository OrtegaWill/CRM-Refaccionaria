import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { routes } from '../app.routes';
import { DEF_VENTAS, LISTA, REP } from './datos-de-prueba';

// IT-1031 (SPEC-REP-001, SPEC-REP-002): ruta real de Reportes, bandera `rep` y guardia de permiso. Literales propios (L4).
const permisos = (...nombres: string[]) => nombres.map((permiso) => ({ permiso, limite: null }));

async function abrir(url: string, rep: boolean, lista: { permiso: string; limite: null }[]) {
  const ctl = configurar(routes, { banderas: { rep } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: lista });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  const pedidas: string[] = [];
  let falla = false;
  const nav = h.navigateByUrl(url).catch(() => (falla = true));
  for (let i = 0; i < 400; i++) {
    await new Promise((r) => setTimeout(r));
    const aRep = ctl.match((r) => r.url === REP);
    for (const r of aRep) {
      pedidas.push(r.request.url);
      if (!r.cancelled) r.flush(LISTA(DEF_VENTAS));
    }
    // Sin bandera o sin permiso nunca llega la petición: basta con dejar asentar la navegación.
    if (aRep.length || i > 80) break;
  }
  await nav;
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
    ctl.match(() => true).forEach((r) => pedidas.push(r.request.url));
  }
  return {
    url: TestBed.inject(Router).url,
    falla,
    pedidas,
    el: h.fixture.nativeElement as HTMLElement,
  };
}

const aRep = (urls: string[]) => urls.filter((u) => u === REP || u.startsWith(`${REP}/`));
const CON_VENTAS = permisos('rep.ventas.consultar', 'core.usuario.administrar');

describe('Ruta de Reportes (IT-1031; SPEC-REP-001 y SPEC-REP-002)', () => {
  afterEach(limpiar);

  it('con `rep` apagada y con permiso, /reportes no coincide y no se pide nada a /rep', async () => {
    const r = await abrir('/reportes', false, CON_VENTAS);
    // Apagada no coincide: sigue la ruta pendiente de la sección, cuya guardia lleva aquí a Administración.
    // Si coincidiera, la guardia de REP mandaría al inicio («/»).
    expect(r.url).toBe('/administracion/usuarios');
    expect(aRep(r.pedidas)).toEqual([]);
  });

  it('con `rep` apagada, un reporte tampoco coincide', async () => {
    const r = await abrir('/reportes/ventas-por-dia', false, CON_VENTAS);
    expect(r.url).not.toContain('reportes');
    expect(aRep(r.pedidas)).toEqual([]);
  });

  it('con `rep` encendida y sin permiso de REP, vuelve al inicio sin pedir nada a /rep', async () => {
    const r = await abrir('/reportes', true, permisos('ven.venta.crear', 'cat.costo.consultar'));
    expect(r.url).toBe('/');
    expect(aRep(r.pedidas)).toEqual([]);
  });

  for (const permiso of [
    'rep.ventas.consultar_propias',
    'rep.taller.consultar',
    'core.bitacora.consultar',
  ])
    it(`con solo ${permiso} entra a la lista y la pide a /rep`, async () => {
      const r = await abrir('/reportes', true, permisos(permiso));
      expect(r.url).toBe('/reportes');
      expect(aRep(r.pedidas)).toContain(REP);
      expect(document.title).toBe('Reportes');
    });

  it('la lista de reportes no tiene violaciones de axe', async () => {
    const r = await abrir('/reportes', true, CON_VENTAS);
    expect(r.url).toBe('/reportes');
    expect(await violacionesAxe(r.el)).toEqual([]);
  });

  it('un reporte que no existe muestra «no disponible», con salida a la lista y sin traza', async () => {
    const r = await abrir('/reportes/reporte-que-no-existe', true, CON_VENTAS);
    expect(r.url).toBe('/reportes/reporte-que-no-existe');
    const aviso = r.el.querySelector('[data-no-disponible]');
    expect(aviso).not.toBeNull();
    expect(aviso?.textContent).toContain('Este reporte no está disponible');
    expect(aviso?.textContent).toContain('Ver mis reportes');
    expect(r.el.textContent).not.toMatch(/exception|stack|undefined|reporte-que-no-existe/i);
    expect(document.title).toBe('Reporte');
  });

  it('si la lista falla, la pantalla del reporte muestra el error con «Reintentar», nunca en blanco', async () => {
    const ctl = configurar(routes, { banderas: { rep: true } });
    const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await p;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: CON_VENTAS });
    await Promise.resolve();
    const h = await RouterTestingHarness.create();
    const nav = h.navigateByUrl('/reportes/ventas-por-dia');
    for (let i = 0; i < 400; i++) {
      await new Promise((r) => setTimeout(r));
      const q = ctl.match(REP);
      if (q.length) {
        q[0].flush(
          { codigo: 'rep.prueba.caida', mensaje: 'No se pudo consultar la lista de reportes.' },
          { status: 503, statusText: 'Service Unavailable' },
        );
        break;
      }
    }
    await nav;
    await asentar(h.fixture);
    const el = h.fixture.nativeElement as HTMLElement;
    const aviso = el.querySelector('[data-error-lista]');
    expect(aviso).not.toBeNull();
    expect(aviso?.textContent?.trim().length).toBeGreaterThan(15);
    expect(aviso?.textContent).not.toMatch(/exception|stack|rep\.prueba\.caida/i);
    const boton = Array.from(aviso!.querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Reintentar'),
    );
    expect(boton).toBeDefined();
    boton!.click();
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
    expect(ctl.match(REP)).toHaveLength(1);
  });
});
