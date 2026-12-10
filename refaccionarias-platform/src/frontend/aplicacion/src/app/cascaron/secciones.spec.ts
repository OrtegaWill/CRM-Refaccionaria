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
