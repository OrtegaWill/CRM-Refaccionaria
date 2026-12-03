import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio, seccionVisible } from '@nucleo';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';
import { DATOS_SECCIONES, prefijosDe } from '../cascaron/secciones';
import { REP } from './datos-de-prueba';

async function ir(url: string, rep: boolean) {
  const ctl = configurar(routes, { banderas: { rep } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl
    .expectOne(`${API}/core/sesiones/permisos`)
    .flush({ permisos: permisos('rep.ventas.consultar') });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  await h.navigateByUrl(url);
  for (let i = 0; i < 6; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
  }
  const pedidos = ctl.match((r) => r.url.startsWith(REP)).length;
  ctl.match(() => true);
  return {
    url: () => TestBed.inject(Router).url,
    el: h.fixture.nativeElement as HTMLElement,
    pedidos,
  };
}

describe('Criterio 6: la sección del riel sigue a la bandera rep (IT-057)', () => {
  it('apagada: la sección no está en el riel ni se habilita con su permiso', () => {
    const s = DATOS_SECCIONES.find((x) => x.id === 'reportes')!;
    expect(prefijosDe(s, { banderas: { rep: false } })).toEqual([]);
    expect(prefijosDe(s, { banderas: {} })).toEqual([]);
    expect(prefijosDe(s, { banderas: { rep: true } })).toEqual(['rep.', 'core.bitacora.consultar']);
  });

  it('IT-057: quien solo tiene core.bitacora.consultar ve la sección con rep encendida', () => {
    const s = DATOS_SECCIONES.find((x) => x.id === 'reportes')!;
    const p = permisos('core.bitacora.consultar');
    expect(seccionVisible(p, prefijosDe(s, { banderas: { rep: true } }))).toBe(true);
    expect(seccionVisible(p, prefijosDe(s, { banderas: { rep: false } }))).toBe(false);
  });
});

describe('Criterio 6: la bandera rep apaga rutas y peticiones (IT-057)', () => {
  afterEach(limpiar);

  it('apagada: /reportes y /reportes/ventas no abren la lista ni la pantalla y no hay peticiones a /rep', async () => {
    const r = await ir('/reportes', false);
    expect(r.el.querySelector('app-lista-reportes, app-reporte')).toBeNull();
    expect(r.pedidos).toBe(0);
    TestBed.resetTestingModule();
    await expect(ir('/reportes/ventas', false)).rejects.toThrow(/Cannot match any routes/);
  });

  it('encendida: /reportes carga la lista y pide GET /rep', async () => {
    const r = await ir('/reportes', true);
    expect(r.url()).toBe('/reportes');
    expect(r.pedidos).toBe(1);
  });
});
