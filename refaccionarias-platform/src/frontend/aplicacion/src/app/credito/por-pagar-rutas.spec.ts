import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';

async function ir(url: string, concedidos: string[], fin: boolean, modulos?: string[]) {
  const ctl = configurar(routes, { banderas: { fin } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({
    permisos: permisos(...concedidos),
    ...(modulos ? { modulosDeLaPc: modulos } : {}),
  });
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

describe('Ruta «Por pagar» de FIN (IT-405; SPEC-FIN-002, DN-25)', () => {
  afterEach(limpiar);

  for (const permiso of ['fin.cxp.administrar', 'fin.cxp.consultar']) {
    it(`se ofrece y se abre con ${permiso}`, async () => {
      const r = await ir('/credito/por-pagar', [permiso], true);
      expect(r.url()).toBe('/credito/por-pagar');
      expect(r.el.querySelector('app-por-pagar')).not.toBeNull();
    });
  }

  it('sin permiso de por pagar no se ofrece ni se abre por la dirección', async () => {
    const otros = ['fin.abono.registrar'];
    const sin = await ir('/credito', otros, true);
    expect(sin.el.textContent).not.toContain('Por pagar');
    TestBed.resetTestingModule();
    const dir = await ir('/credito/por-pagar', otros, true);
    expect(dir.url()).not.toBe('/credito/por-pagar');
  });

  it('con la bandera de FIN apagada no existe', async () => {
    await expect(ir('/credito/por-pagar', ['fin.cxp.administrar'], false)).rejects.toThrow(
      /Cannot match any routes/,
    );
  });

  it('«Pagos a proveedores» pide fin.cxp.administrar: con solo consultar no se ofrece ni se abre', async () => {
    const adm = await ir('/credito/pagos-proveedor', ['fin.cxp.administrar'], true);
    expect(adm.url()).toBe('/credito/pagos-proveedor');
    expect(adm.el.querySelector('app-pagos-proveedor')).not.toBeNull();
    TestBed.resetTestingModule();
    const solo = await ir('/credito/pagos-proveedor', ['fin.cxp.consultar'], true);
    expect(solo.url()).not.toBe('/credito/pagos-proveedor');
  });
});
