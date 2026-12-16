import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AdministracionDePcsServicio } from './administracion-de-pcs.servicio';

const P = '/api/v1/portal';

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return {
    s: TestBed.inject(AdministracionDePcsServicio),
    ctl: TestBed.inject(HttpTestingController),
  };
}

describe('Portal: servicio de administración de PCs (IT-696; SPEC-SYN-003 §6)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('CP-SYN-003: las cajas se piden por la sucursal de la ruta y se devuelven los elementos', async () => {
    const { s, ctl } = montar();
    const r = s.cajas('suc-a');
    const p = ctl.expectOne(`${P}/sucursales/suc-a/cajas`);
    expect(p.request.method).toBe('GET');
    const elemento = {
      id: 'cj-1',
      clave: 'K1',
      nombre: 'Uno',
      dispositivoId: null,
      activa: true,
      turnoAbierto: false,
    };
    p.flush({ elementos: [elemento] });
    expect(await r).toEqual({ ok: true, valor: [elemento] });
  });

  it('mutación 3: renombrar, reactivar y reasignar van cada uno a su ruta con su cuerpo exacto', () => {
    const { s, ctl } = montar();
    void s.renombrar('pc-1', 'Mostrador ficticio');
    const a = ctl.expectOne(`${P}/pcs/pc-1/renombrar`);
    expect(a.request.method).toBe('POST');
    expect(a.request.body).toEqual({ nombre: 'Mostrador ficticio' });
    a.flush({});
    void s.reactivar('pc-2');
    const b = ctl.expectOne(`${P}/pcs/pc-2/reactivar`);
    expect(b.request.method).toBe('POST');
    expect(b.request.body).toEqual({});
    b.flush({});
    void s.reasignar('pc-3', 'cj-9');
    const c = ctl.expectOne(`${P}/pcs/pc-3/reasignar`);
    expect(c.request.body).toEqual({ cajaId: 'cj-9' });
    c.flush({});
  });

  it('mutación 5: reasignar sin caja manda cajaId null', () => {
    const { s, ctl } = montar();
    void s.reasignar('pc-3', null);
    const c = ctl.expectOne(`${P}/pcs/pc-3/reasignar`);
    expect(Object.keys(c.request.body as object)).toEqual(['cajaId']);
    expect(c.request.body).toEqual({ cajaId: null });
    c.flush({});
  });

  it('mutación 6 y 7: un 409 no es éxito; el texto sale del código, no del estado', async () => {
    const { s, ctl } = montar();
    const a = s.reactivar('pc-1');
    ctl
      .expectOne(`${P}/pcs/pc-1/reactivar`)
      .flush(
        { codigo: 'syn.dispositivo.transicion_invalida', mensaje: 'x' },
        { status: 409, statusText: 'Conflict' },
      );
    const ra = await a;
    expect(ra.ok).toBe(false);
    const b = s.reasignar('pc-1', 'cj-1');
    ctl
      .expectOne(`${P}/pcs/pc-1/reasignar`)
      .flush(
        { codigo: 'pos.caja.inactiva', mensaje: 'x' },
        { status: 409, statusText: 'Conflict' },
      );
    const rb = await b;
    if (ra.ok || rb.ok) throw new Error('esperaba errores');
    expect(ra.error.codigo).toBe('syn.dispositivo.transicion_invalida');
    expect(rb.error.codigo).toBe('pos.caja.inactiva');
    expect(ra.error.mensaje).not.toBe(rb.error.mensaje);
  });

  it('el campo nombre del 422 llega por campo; sin red, estado 0', async () => {
    const { s, ctl } = montar();
    const a = s.renombrar('pc-1', '');
    ctl.expectOne(`${P}/pcs/pc-1/renombrar`).flush(
      {
        codigo: 'syn.datos_invalidos',
        mensaje: 'x',
        detalle: [{ campo: 'nombre', mensaje: 'Nombre ficticio inválido.' }],
      },
      { status: 422, statusText: 'Unprocessable' },
    );
    const r = await a;
    if (r.ok) throw new Error('esperaba error');
    expect(r.error.campos).toEqual({ nombre: 'Nombre ficticio inválido.' });
    const b = s.cajas('suc-1');
    ctl.expectOne(`${P}/sucursales/suc-1/cajas`).error(new ProgressEvent('error'));
    const rb = await b;
    if (rb.ok) throw new Error('esperaba error');
    expect(rb.error.estado).toBe(0);
  });
});
