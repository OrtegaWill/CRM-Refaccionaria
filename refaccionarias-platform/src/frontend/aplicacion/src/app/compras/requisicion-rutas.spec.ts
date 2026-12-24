import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';

async function ir(url: string, concedidos: string[], com = true) {
  const ctl = configurar(routes, { banderas: { com } });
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
  // Diseño 2026-12: las subsecciones que no son pestaña están en «Más opciones»; se abre para ver todas las ofrecidas.
  (h.fixture.nativeElement as HTMLElement)
    .querySelector<HTMLButtonElement>('[data-mas-opciones]')
    ?.click();
  await asentar(h.fixture);
  return { url: () => TestBed.inject(Router).url, el: h.fixture.nativeElement as HTMLElement };
}

describe('Rutas de requisiciones y cotizaciones (IT-402; SPEC-COM-002 §9)', () => {
  afterEach(limpiar);

  it('con la bandera com apagada, ninguna de las tres subrutas coincide', async () => {
    await expect(
      ir('/compras/requisiciones', ['com.requisicion.registrar'], false),
    ).rejects.toThrow(/Cannot match any routes/);
  });

  it('requisiciones se abre con com.requisicion.registrar o con com.compra.registrar', async () => {
    const pide = await ir('/compras/requisiciones', ['com.requisicion.registrar']);
    expect(pide.url()).toBe('/compras/requisiciones');
    TestBed.resetTestingModule();
    const compra = await ir('/compras/requisiciones', ['com.compra.registrar']);
    expect(compra.url()).toBe('/compras/requisiciones');
    TestBed.resetTestingModule();
    const ninguno = await ir('/compras/requisiciones', ['com.recepcion.registrar']);
    expect(ninguno.url()).not.toBe('/compras/requisiciones');
  });

  it('cotizaciones y comparación piden com.compra.registrar y cat.costo.consultar: sin el costo ni se ofrecen ni se abren', async () => {
    for (const ruta of ['cotizaciones', 'comparacion']) {
      const sinCosto = await ir(`/compras/${ruta}`, ['com.compra.registrar']);
      expect(sinCosto.url()).not.toBe(`/compras/${ruta}`);
      TestBed.resetTestingModule();
      const con = await ir(`/compras/${ruta}`, ['com.compra.registrar', 'cat.costo.consultar']);
      expect(con.url()).toBe(`/compras/${ruta}`);
      TestBed.resetTestingModule();
    }
    const menu = await ir('/compras', ['com.compra.registrar']);
    expect(menu.el.textContent).not.toContain('Cotizaciones de proveedor');
    expect(menu.el.textContent).not.toContain('Comparar cotizaciones');
    expect(menu.el.textContent).toContain('Requisiciones');
  });
});
