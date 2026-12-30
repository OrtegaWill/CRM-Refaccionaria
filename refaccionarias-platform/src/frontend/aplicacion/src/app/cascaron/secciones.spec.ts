import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';
import { DATOS_SECCIONES, prefijosDe } from './secciones';

const compras = DATOS_SECCIONES.find((s) => s.id === 'compras')!;

describe('Sección Compras con permisos de FIN (IT-472; hallazgo de IT-470)', () => {
  it('con la bandera com encendida la habilita también fin.cxp.administrar; apagada, no', () => {
    expect(prefijosDe(compras, { banderas: { com: true } as never })).toEqual([
      'com.',
      'fin.cxp.administrar',
    ]);
    expect(prefijosDe(compras, { banderas: { com: false } as never })).toEqual(['com.']);
  });

  it('no abre la sección con otros permisos de FIN', () => {
    expect(prefijosDe(compras, { banderas: { com: true } as never })).not.toContain('fin.');
  });
});

async function ir(url: string, concedidos: string[]) {
  const ctl = configurar(routes, { banderas: { com: true } });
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

// La prueba positiva (entra a /compras/documentos-proveedor con solo fin.cxp.administrar) vive tras IT-470: esa ruta aún no está en esta base.
describe('Rutas de Compras para quien solo administra cuentas por pagar (IT-472)', () => {
  afterEach(limpiar);

  it('no abre las demás pantallas de Compras por su dirección', async () => {
    let primera = true;
    for (const ruta of ['directas', 'ordenes', 'requisiciones', 'sugerencia']) {
      if (!primera) TestBed.resetTestingModule();
      primera = false;
      const r = await ir(`/compras/${ruta}`, ['fin.cxp.administrar']);
      expect(r.url()).not.toBe(`/compras/${ruta}`);
    }
  });

  it('sin fin.cxp.administrar ni permiso com. no entra a Compras', async () => {
    const r = await ir('/compras/directas', ['fin.credito.consultar']);
    expect(r.url()).not.toBe('/compras/directas');
  });
});

const administracion = DATOS_SECCIONES.find((s) => s.id === 'administracion')!;

describe('Riel de Administración para quien solo tiene syn.version.confirmar (IT-711)', () => {
  it('AC1: prefijosDe incluye el permiso exacto, sin bandera; no incluye syn. ni syn.version.', () => {
    const prefijos = prefijosDe(administracion, { banderas: {} });
    expect(prefijos).toContain('syn.version.confirmar');
    expect(prefijos).not.toContain('syn.');
    expect(prefijos).not.toContain('syn.version.');
  });

  it('AC1: con las banderas apagadas, los prefijos con bandera de IT-017, IT-020, IT-073 e IT-120 siguen fuera', () => {
    expect(prefijosDe(administracion, { banderas: {} })).toEqual([
      'core.',
      'syn.version.confirmar',
      'syn.salto_folios.solicitar',
    ]);
  });
});

describe('Rutas de Administración para quien solo tiene syn.version.confirmar (IT-711)', () => {
  afterEach(limpiar);

  it('AC2: con solo syn.version.confirmar, /administracion termina en versiones-en-espera', async () => {
    const r = await ir('/administracion', ['syn.version.confirmar']);
    expect(r.url()).toBe('/administracion/versiones-en-espera');
  });

  it('AC2: con syn.estado.consultar (sin el permiso exacto) no entra a /administracion', async () => {
    const r = await ir('/administracion', ['syn.estado.consultar']);
    expect(r.url()).not.toBe('/administracion');
  });

  it('AC2: con solo syn.version.confirmar no abre Usuarios', async () => {
    const r = await ir('/administracion/usuarios', ['syn.version.confirmar']);
    expect(r.url()).not.toBe('/administracion/usuarios');
  });
});

describe('Saltos de folios: quién ve la sección (IT-1324, AC-15)', () => {
  afterEach(limpiar);

  it('con solo syn.salto_folios.solicitar, /administracion termina en saltos-de-folios', async () => {
    const r = await ir('/administracion', ['syn.salto_folios.solicitar']);
    expect(r.url()).toBe('/administracion/saltos-de-folios');
  });

  it('con solo syn.salto_folios.firmar no entra a Administración ni por la dirección', async () => {
    const r = await ir('/administracion/saltos-de-folios', ['syn.salto_folios.firmar']);
    expect(r.url()).not.toContain('saltos-de-folios');
  });

  it('con otro permiso de administración no abre saltos de folios por la dirección', async () => {
    const r = await ir('/administracion/saltos-de-folios', ['core.usuario.administrar']);
    expect(r.url()).toBe('/administracion/usuarios');
  });
});
