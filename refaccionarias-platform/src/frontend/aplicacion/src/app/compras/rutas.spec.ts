import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { routes } from '../app.routes';

async function ir(url: string, concedidos: string[], com: boolean, modulos?: string[]) {
  const ctl = configurar(routes, { banderas: { com } });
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
  // Diseño 2026-12: las subsecciones que no son pestaña están en «Más opciones»; se abre para ver todas las ofrecidas.
  (h.fixture.nativeElement as HTMLElement)
    .querySelector<HTMLButtonElement>('[data-mas-opciones]')
    ?.click();
  await asentar(h.fixture);
  return { url: () => TestBed.inject(Router).url, el: h.fixture.nativeElement as HTMLElement };
}

const RECIBE = ['com.recepcion.registrar'];

describe('Rutas de COM detrás de la bandera com (IT-038)', () => {
  afterEach(limpiar);

  it('con la bandera apagada, /compras sigue siendo la pantalla pendiente de siempre', async () => {
    const r = await ir('/compras', RECIBE, false);
    expect(r.url()).toBe('/compras');
    expect(r.el.querySelector('app-pantalla-pendiente')).not.toBeNull();
    expect(r.el.querySelector('app-seccion-con-subsecciones')).toBeNull();
  });

  it('con la bandera apagada, una subruta no coincide con ninguna ruta', async () => {
    await expect(ir('/compras/directas', RECIBE, false)).rejects.toThrow(/Cannot match any routes/);
  });

  it('encendida, /compras va a la primera subsección con permiso', async () => {
    const r = await ir('/compras', RECIBE, true);
    expect(r.url()).toBe('/compras/directas');
  });

  it('criterio 3: el historial de costos solo se ofrece, y se abre por la dirección, con cat.costo.consultar', async () => {
    const sin = await ir('/compras', RECIBE, true);
    expect(sin.el.textContent).not.toContain('Historial de costos');
    TestBed.resetTestingModule();
    const dir = await ir('/compras/costos', RECIBE, true);
    expect(dir.url()).not.toBe('/compras/costos');
    TestBed.resetTestingModule();
    const con = await ir('/compras', [...RECIBE, 'cat.costo.consultar'], true);
    expect(con.el.textContent).toContain('Historial de costos');
  });

  it('una PC cuyo tipo no admite com no abre /compras y se le dice por qué', async () => {
    const r = await ir('/compras', RECIBE, true, ['ven', 'cat']);
    expect(r.url()).toContain('/modulo-no-admitido');
    expect(r.url()).toContain('seccion=compras');
    TestBed.resetTestingModule();
    const ok = await ir('/compras', RECIBE, true, ['com']);
    expect(ok.url()).toBe('/compras/directas');
  });

  it('una PC que no admite com tampoco abre una subsección por la dirección', async () => {
    const r = await ir('/compras/directas', RECIBE, true, ['ven']);
    expect(r.url()).toContain('/modulo-no-admitido');
  });

  it('IT-116: productos por proveedor solo se ofrece y se abre con com.compra.registrar', async () => {
    const sin = await ir('/compras/productos-proveedor', RECIBE, true);
    expect(sin.url()).not.toBe('/compras/productos-proveedor');
    TestBed.resetTestingModule();
    const con = await ir('/compras/productos-proveedor', ['com.compra.registrar'], true);
    expect(con.url()).toBe('/compras/productos-proveedor');
    expect(con.el.textContent).toContain('Productos por proveedor');
  });

  it('IT-146: la sugerencia de compra solo se ofrece y se abre con com.compra.registrar', async () => {
    const sin = await ir('/compras/sugerencia', RECIBE, true);
    expect(sin.url()).not.toBe('/compras/sugerencia');
    TestBed.resetTestingModule();
    const con = await ir('/compras/sugerencia', ['com.compra.registrar'], true);
    expect(con.url()).toBe('/compras/sugerencia');
  });

  it('IT-470: documentos del proveedor se ofrece y se abre con com.documento_proveedor.registrar', async () => {
    const sin = await ir('/compras/documentos-proveedor', RECIBE, true);
    expect(sin.url()).not.toBe('/compras/documentos-proveedor');
    TestBed.resetTestingModule();
    const con = await ir(
      '/compras/documentos-proveedor',
      ['com.documento_proveedor.registrar'],
      true,
    );
    expect(con.url()).toBe('/compras/documentos-proveedor');
    TestBed.resetTestingModule();
    // IT-472 abrió la sección Compras a `fin.cxp.administrar`: este solo permiso lee los documentos del proveedor
    // (la condición de la ruta lo admite), pero las demás subpantallas siguen pidiendo `com.`.
    const cxp = await ir('/compras/documentos-proveedor', ['fin.cxp.administrar'], true);
    expect(cxp.url()).toBe('/compras/documentos-proveedor');
    TestBed.resetTestingModule();
    const otra = await ir('/compras/sugerencia', ['fin.cxp.administrar'], true);
    expect(otra.url()).not.toBe('/compras/sugerencia');
  });
});
