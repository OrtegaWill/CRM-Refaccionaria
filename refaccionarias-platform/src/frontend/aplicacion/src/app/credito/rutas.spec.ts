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

const CAJA = ['fin.abono.registrar'];

describe('Rutas de FIN detrás de la bandera fin (IT-038)', () => {
  afterEach(limpiar);

  it('con la bandera apagada, /credito sigue siendo la pantalla pendiente de siempre', async () => {
    const r = await ir('/credito', CAJA, false);
    expect(r.url()).toBe('/credito');
    expect(r.el.querySelector('app-pantalla-pendiente')).not.toBeNull();
    expect(r.el.querySelector('app-seccion-con-subsecciones')).toBeNull();
  });

  it('con la bandera apagada, una subruta no coincide con ninguna ruta', async () => {
    await expect(ir('/credito/por-cobrar', CAJA, false)).rejects.toThrow(/Cannot match any routes/);
  });

  it('encendida, /credito va a la primera subsección con permiso', async () => {
    const r = await ir('/credito', CAJA, true);
    expect(r.url()).toBe('/credito/por-cobrar');
  });

  it('D7: con crédito y abono, /credito abre «Por cobrar», la primera pestaña, y no «Crédito de clientes»', async () => {
    const r = await ir('/credito', [...CAJA, 'fin.credito.administrar'], true);
    expect(r.url()).toBe('/credito/por-cobrar');
  });

  it('D7: sin permiso de «Por cobrar», /credito abre la primera que sí puede ver', async () => {
    const r = await ir('/credito', ['fin.cxp.consultar'], true);
    expect(r.url()).toBe('/credito/por-pagar');
  });

  it('D7: las pestañas de Crédito siguen en el orden del prototipo', async () => {
    const todo = await ir(
      '/credito',
      [...CAJA, 'fin.credito.administrar', 'fin.cxp.administrar'],
      true,
    );
    const pestanas = [...todo.el.querySelectorAll('nav.subsecciones > ul > li > a')].map((a) =>
      a.textContent?.trim(),
    );
    expect(pestanas).toEqual(['Por cobrar', 'Crédito de clientes', 'Por pagar', 'Abonos']);
  });

  it('«Crédito de clientes» solo se ofrece, y se abre por la dirección, con fin.credito.administrar', async () => {
    const sin = await ir('/credito', CAJA, true);
    expect(sin.el.textContent).not.toContain('Crédito de clientes');
    expect(sin.el.textContent).toContain('Abonos');
    TestBed.resetTestingModule();
    const dir = await ir('/credito/clientes', CAJA, true);
    expect(dir.url()).not.toBe('/credito/clientes');
    TestBed.resetTestingModule();
    const con = await ir('/credito', [...CAJA, 'fin.credito.administrar'], true);
    expect(con.el.textContent).toContain('Crédito de clientes');
  });

  it('«Saldos iniciales» solo se ofrece, y se abre por la dirección, con fin.saldo_inicial.cargar (§14.5)', async () => {
    const otros = [...CAJA, 'fin.credito.administrar', 'fin.saldo_inicial.autorizar_reversa'];
    const sin = await ir('/credito', otros, true);
    expect(sin.el.textContent).not.toContain('Saldos iniciales');
    TestBed.resetTestingModule();
    const dir = await ir('/credito/saldos-iniciales', otros, true);
    expect(dir.url()).not.toBe('/credito/saldos-iniciales');
    TestBed.resetTestingModule();
    const con = await ir('/credito', ['fin.saldo_inicial.cargar'], true);
    expect(con.url()).toBe('/credito/saldos-iniciales');
    expect(con.el.querySelector('app-saldos-iniciales')).not.toBeNull();
  });

  it('una PC cuyo tipo no admite fin no abre /credito y se le dice por qué', async () => {
    const r = await ir('/credito', CAJA, true, ['ven', 'cat']);
    expect(r.url()).toContain('/modulo-no-admitido');
    expect(r.url()).toContain('seccion=credito');
    TestBed.resetTestingModule();
    const ok = await ir('/credito', CAJA, true, ['fin']);
    expect(ok.url()).toBe('/credito/por-cobrar');
  });

  it('una PC que no admite fin tampoco abre una subsección por la dirección', async () => {
    const r = await ir('/credito/por-cobrar', CAJA, true, ['ven']);
    expect(r.url()).toContain('/modulo-no-admitido');
  });

  it('«Saldos a favor de proveedores» se abre con fin.cxp.administrar o consultar, y sin ellos no (IT-631)', async () => {
    for (const permiso of ['fin.cxp.administrar', 'fin.cxp.consultar']) {
      TestBed.resetTestingModule();
      const r = await ir('/credito/saldos-favor-proveedor', [permiso], true);
      expect(r.url()).toBe('/credito/saldos-favor-proveedor');
      expect(r.el.querySelector('app-saldos-favor-proveedor')).not.toBeNull();
    }
    TestBed.resetTestingModule();
    const sin = await ir('/credito', CAJA, true);
    expect(sin.el.textContent).not.toContain('Saldos a favor de proveedores');
    TestBed.resetTestingModule();
    const dir = await ir('/credito/saldos-favor-proveedor', CAJA, true);
    expect(dir.url()).not.toBe('/credito/saldos-favor-proveedor');
  });

  it('«Estado de cuenta de proveedores» se abre con fin.cxp.administrar o consultar, y sin ellos no (IT-636)', async () => {
    for (const permiso of ['fin.cxp.administrar', 'fin.cxp.consultar']) {
      TestBed.resetTestingModule();
      const r = await ir('/credito/estado-cuenta-proveedor', [permiso], true);
      expect(r.url()).toBe('/credito/estado-cuenta-proveedor');
      expect(r.el.querySelector('app-estado-cuenta-proveedor')).not.toBeNull();
    }
    TestBed.resetTestingModule();
    const sin = await ir('/credito', [...CAJA, 'fin.credito.administrar'], true);
    expect(sin.el.textContent).not.toContain('Estado de cuenta de proveedores');
    TestBed.resetTestingModule();
    const dir = await ir(
      '/credito/estado-cuenta-proveedor',
      [...CAJA, 'fin.credito.administrar'],
      true,
    );
    expect(dir.url()).not.toBe('/credito/estado-cuenta-proveedor');
  });
});
