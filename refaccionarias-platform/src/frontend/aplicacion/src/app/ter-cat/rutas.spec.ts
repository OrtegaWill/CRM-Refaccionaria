import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';

async function ir(url: string, concedidos: string[], terCat: boolean, venPos = false) {
  const ctl = configurar(routes, { banderas: { terCat, venPos } });
  await conSesion(ctl, permisos(...concedidos));
  const h = await RouterTestingHarness.create();
  await h.navigateByUrl(url);
  for (let i = 0; i < 4; i++) {
    await asentar(h.fixture);
    await new Promise((r) => setTimeout(r));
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
  return { h, url: () => TestBed.inject(Router).url, el: h.fixture.nativeElement as HTMLElement };
}

describe('Rutas de TER y CAT detrás de la bandera terCat (IT-024)', () => {
  afterEach(limpiar);

  it.each([
    ['/clientes', 'ter.tercero.consultar'],
    ['/catalogo', 'cat.producto.consultar'],
  ])(
    'con la bandera apagada, %s sigue siendo la pantalla pendiente de siempre',
    async (ruta, permiso) => {
      const r = await ir(ruta, [permiso], false);
      expect(r.url()).toBe(ruta);
      expect(r.el.querySelector('app-pantalla-pendiente')).not.toBeNull();
      expect(r.el.querySelector('app-seccion-con-subsecciones')).toBeNull();
    },
  );

  it('con la bandera apagada una subruta como /clientes/unidades no coincide con ninguna ruta', async () => {
    await expect(ir('/clientes/unidades', ['ter.unidad.administrar'], false)).rejects.toThrow(
      /Cannot match any routes/,
    );
  });

  it('encendida, /clientes va a la primera subsección con permiso y las demás no se ofrecen', async () => {
    const r = await ir('/clientes', ['ter.unidad.administrar'], true);
    expect(r.url()).toBe('/clientes/unidades');
    expect(r.el.textContent).not.toContain('Terceros');
  });

  it('encendida, una subsección sin permiso redirige a la sección en vez de abrirse', async () => {
    const r = await ir('/catalogo/importacion', ['cat.producto.consultar'], true);
    expect(r.url()).not.toBe('/catalogo/importacion');
  });

  it('IT-029 C6: el margen mínimo solo se ofrece con cat.costo.consultar; impuestos con consultar', async () => {
    const sin = await ir('/catalogo', ['cat.producto.consultar'], true);
    expect(sin.el.textContent).toContain('Impuestos');
    expect(sin.el.textContent).not.toContain('Margen mínimo');
    TestBed.resetTestingModule();
    const con = await ir('/catalogo', ['cat.producto.consultar', 'cat.costo.consultar'], true);
    expect(con.el.textContent).toContain('Margen mínimo');
  });

  it('IT-029 C6: por la dirección, /catalogo/margenes sin cat.costo.consultar no se abre', async () => {
    const r = await ir('/catalogo/margenes', ['cat.producto.consultar'], true);
    expect(r.url()).not.toBe('/catalogo/margenes');
  });

  it('IT-029 C1: Clasificaciones de clientes y tipos de unidad cuelgan de /clientes', async () => {
    const r = await ir('/clientes', ['ter.tercero.consultar'], true);
    expect(r.el.textContent).toContain('Clasificaciones');
  });

  it('IMP-5: /clientes/importacion sin ter.tercero.importar no se abre ni se ofrece', async () => {
    const r = await ir(
      '/clientes/importacion',
      ['ter.tercero.consultar', 'ter.tercero.crear', 'ter.tercero.editar'],
      true,
    );
    expect(r.url()).toBe('/clientes/terceros');
    expect(r.el.querySelector('app-importacion-de-terceros')).toBeNull();
    expect(r.el.querySelector('a[href="/clientes/importacion"]')).toBeNull();
  });

  it('IMP-5: con ter.tercero.importar la subsección se ofrece y abre', async () => {
    const r = await ir(
      '/clientes/importacion',
      ['ter.tercero.consultar', 'ter.tercero.importar'],
      true,
    );
    expect(r.url()).toBe('/clientes/importacion');
    expect(r.el.querySelector('app-importacion-de-terceros')).not.toBeNull();
    expect(r.el.querySelector('a[href="/clientes/importacion"]')?.textContent).toContain(
      'Importación',
    );
  });

  it('con la bandera apagada /clientes/importacion no coincide con ninguna ruta', async () => {
    await expect(ir('/clientes/importacion', ['ter.tercero.importar'], false)).rejects.toThrow(
      /Cannot match any routes/,
    );
  });

  it('IT-600: la política por sucursal solo se ofrece y abre con cat.precio.administrar', async () => {
    const sin = await ir('/catalogo/politicas-sucursal', ['cat.precio.consultar'], true);
    expect(sin.url()).not.toBe('/catalogo/politicas-sucursal');
    expect(sin.el.textContent).not.toContain('Política por sucursal');
    expect(sin.el.textContent).toContain('Precios de sucursal');
    TestBed.resetTestingModule();
    const con = await ir(
      '/catalogo/politicas-sucursal',
      ['cat.precio.consultar', 'cat.precio.administrar'],
      true,
    );
    expect(con.url()).toBe('/catalogo/politicas-sucursal');
    expect(con.el.querySelector('app-politicas-sucursal')).not.toBeNull();
  });

  it('IT-600: precios de sucursal se abre con cat.precio.consultar y no sin él', async () => {
    const con = await ir('/catalogo/precios-sucursal', ['cat.precio.consultar'], true);
    expect(con.url()).toBe('/catalogo/precios-sucursal');
    expect(con.el.querySelector('app-precios-sucursal')).not.toBeNull();
    TestBed.resetTestingModule();
    const sin = await ir('/catalogo/precios-sucursal', ['cat.producto.consultar'], true);
    expect(sin.url()).not.toBe('/catalogo/precios-sucursal');
  });

  it('IT-620: consumos por unidad se ofrece y abre con rep.ventas.consultar y venPos', async () => {
    const r = await ir(
      '/clientes/consumos',
      ['ter.tercero.consultar', 'rep.ventas.consultar'],
      true,
      true,
    );
    expect(r.url()).toBe('/clientes/consumos');
    expect(r.el.querySelector('app-consumos-por-unidad')).not.toBeNull();
    expect(r.el.querySelector('a[href="/clientes/consumos"]')?.textContent).toContain(
      'Consumos por unidad',
    );
  });

  it('IT-620: sin rep.ventas.consultar no se abre ni se ofrece', async () => {
    const r = await ir('/clientes/consumos', ['ter.tercero.consultar'], true, true);
    expect(r.url()).toBe('/clientes/terceros');
    expect(r.el.querySelector('app-consumos-por-unidad')).toBeNull();
    expect(r.el.querySelector('a[href="/clientes/consumos"]')).toBeNull();
  });

  it('IT-620: con venPos apagada no se abre ni se ofrece aunque haya permiso', async () => {
    const r = await ir(
      '/clientes/consumos',
      ['ter.tercero.consultar', 'rep.ventas.consultar'],
      true,
      false,
    );
    expect(r.url()).toBe('/clientes/terceros');
    expect(r.el.querySelector('app-consumos-por-unidad')).toBeNull();
    expect(r.el.querySelector('a[href="/clientes/consumos"]')).toBeNull();
  });
});
