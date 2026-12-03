import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';

type Banderas = Record<string, boolean>;

async function ir(url: string, concedidos: string[], banderas: Banderas) {
  const ctl = configurar(routes, { banderas });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisos(...concedidos) });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  await h.navigateByUrl(url);
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
  }
  ctl.match(() => true);
  return { url: () => TestBed.inject(Router).url, el: h.fixture.nativeElement as HTMLElement };
}

const SOLO_VEN_POS: Banderas = { venPos: true };
const PERMISOS_COTIZAR = ['ven.venta.crear', 'ven.cotizacion.crear'];

describe('Banderas propias de cotizaciones y devoluciones (IT-049, criterio 1)', () => {
  afterEach(limpiar);

  it('con solo venPos, el menú de /ventas no ofrece Cotizaciones aunque haya permiso', async () => {
    const r = await ir('/ventas', PERMISOS_COTIZAR, SOLO_VEN_POS);
    expect(r.el.textContent).toContain('Documentos');
    expect(r.el.textContent).not.toContain('Cotizaciones');
  });

  it('con solo venPos, la ruta /ventas/cotizaciones no se abre', async () => {
    const r = await ir('/ventas/cotizaciones', PERMISOS_COTIZAR, SOLO_VEN_POS);
    expect(r.url()).not.toBe('/ventas/cotizaciones');
    expect(r.el.querySelector('app-cotizaciones')).toBeNull();
  });

  it('con la bandera cotizaciones encendida, el menú y la ruta existen', async () => {
    const banderas = { ...SOLO_VEN_POS, cotizaciones: true };
    const r = await ir('/ventas/cotizaciones', PERMISOS_COTIZAR, banderas);
    expect(r.url()).toBe('/ventas/cotizaciones');
    expect(r.el.textContent).toContain('Cotizaciones');
  });

  it('con solo venPos, la venta de mostrador no ofrece guardar como cotización', async () => {
    const r = await ir('/venta', PERMISOS_COTIZAR, SOLO_VEN_POS);
    expect(r.el.querySelector('app-venta-mostrador')).not.toBeNull();
    expect(r.el.querySelector('[data-guardar-cotizacion]')).toBeNull();
  });
});

