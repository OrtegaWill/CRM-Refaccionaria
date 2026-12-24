import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';

async function ir(url: string, concedidos: string[], aut: boolean) {
  const ctl = configurar(routes, { banderas: { terCat: true, aut } });
  await conSesion(ctl, permisos(...concedidos));
  const h = await RouterTestingHarness.create();
  await h.navigateByUrl(url);
  for (let i = 0; i < 5; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r, 5));
  }
  // Diseño 2026-12: en Catálogo las pestañas que no son principales van en «Más opciones»; se abre para verlas todas.
  const mas = (h.fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(
    '[data-mas-opciones]',
  );
  if (mas) {
    mas.click();
    await asentar(h.fixture);
  }
  ctl.match(() => true);
  return { url: () => TestBed.inject(Router).url, el: h.fixture.nativeElement as HTMLElement };
}

const VENDEDOR = ['cat.producto.consultar', 'cat.precio.consultar', 'inv.existencia.consultar'];

describe('Rutas de AUT detrás de la bandera aut (IT-032)', () => {
  afterEach(limpiar);

  it('con la bandera apagada, /catalogo no cambia: sin Buscar partes ni subrutas de AUT', async () => {
    const r = await ir('/catalogo', VENDEDOR, false);
    expect(r.el.textContent).toContain('Conceptos');
    expect(r.el.textContent).not.toContain('Buscar partes');
    expect(r.el.textContent).not.toContain('Partes por vehículo');
  });

  it('con la bandera apagada, /catalogo/buscar redirige y no abre la pantalla', async () => {
    const r = await ir('/catalogo/buscar', VENDEDOR, false);
    expect(r.url()).not.toBe('/catalogo/buscar');
    expect(r.el.querySelector('app-busqueda-mostrador')).toBeNull();
  });

  it('encendida, un vendedor ve la búsqueda y las partes por vehículo, pero no la administración', async () => {
    const r = await ir('/catalogo', VENDEDOR, true);
    expect(r.el.textContent).toContain('Buscar partes');
    expect(r.el.textContent).toContain('Partes por vehículo');
    for (const t of [
      'Aplicaciones',
      'Referencias cruzadas',
      'Vínculos y números alternos',
      'Versiones del catálogo',
    ])
      expect(r.el.textContent).not.toContain(t);
  });

  it('cada pantalla de administración solo se ofrece con su permiso', async () => {
    const revisor = await ir(
      '/catalogo',
      ['cat.producto.consultar', 'aut.compatibilidad.revisar'],
      true,
    );
    for (const t of ['Aplicaciones', 'Referencias cruzadas', 'Vínculos y números alternos'])
      expect(revisor.el.textContent).toContain(t);
    expect(revisor.el.textContent).not.toContain('Versiones del catálogo');
    TestBed.resetTestingModule();
    const importador = await ir(
      '/catalogo',
      ['cat.producto.consultar', 'aut.catalogo.importar'],
      true,
    );
    expect(importador.el.textContent).toContain('Versiones del catálogo');
    expect(importador.el.textContent).not.toContain('Referencias cruzadas');
  });

  it('por la dirección, una pantalla sin su permiso no se abre', async () => {
    const r = await ir('/catalogo/versiones', VENDEDOR, true);
    expect(r.url()).not.toBe('/catalogo/versiones');
    expect(r.el.querySelector('app-versiones')).toBeNull();
  });

  it('encendida y con permiso, /catalogo/buscar abre la búsqueda de mostrador', async () => {
    const r = await ir('/catalogo/buscar', VENDEDOR, true);
    expect(r.url()).toBe('/catalogo/buscar');
    expect(r.el.querySelector('app-busqueda-mostrador')).not.toBeNull();
  });
});
