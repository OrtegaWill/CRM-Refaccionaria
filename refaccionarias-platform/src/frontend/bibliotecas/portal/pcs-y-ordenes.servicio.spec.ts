import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PcsYOrdenesServicio } from './pcs-y-ordenes.servicio';

const P = '/api/v1/portal';

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return { s: TestBed.inject(PcsYOrdenesServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Portal: servicio de PCs y órdenes (IT-678; SPEC-SYN-003 §6)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('las PCs se piden por la sucursal de la ruta', async () => {
    const { s, ctl } = montar();
    const r = s.pcs('suc-a');
    const p = ctl.expectOne(`${P}/sucursales/suc-a/pcs`);
    expect(p.request.method).toBe('GET');
    p.flush({ elementos: [] });
    expect(await r).toEqual({ ok: true, valor: [] });
  });

  it('mutación 2: suspender y revocar van cada uno a su ruta, con cuerpo vacío', () => {
    const { s, ctl } = montar();
    void s.ordenar('pc-1', 'suspender');
    const su = ctl.expectOne(`${P}/pcs/pc-1/suspender`);
    expect(su.request.method).toBe('POST');
    expect(su.request.body).toEqual({});
    su.flush({});
    void s.ordenar('pc-2', 'revocar');
    const re = ctl.expectOne(`${P}/pcs/pc-2/revocar`);
    expect(re.request.method).toBe('POST');
    expect(re.request.body).toEqual({});
    re.flush({});
  });

  it('mutación 2: cancelar es DELETE a la orden', () => {
    const { s, ctl } = montar();
    void s.cancelar('o-9');
    const c = ctl.expectOne(`${P}/ordenes/o-9`);
    expect(c.request.method).toBe('DELETE');
    c.flush({});
  });

  it('mutación 4: sin filtros no manda parámetros; con ellos, sucursal y estado', async () => {
    const { s, ctl } = montar();
    void s.ordenes({});
    const sin = ctl.expectOne(`${P}/ordenes`);
    expect(sin.request.params.keys()).toEqual([]);
    sin.flush({ elementos: [] });
    void s.ordenes({ sucursalId: 'suc-b', estado: 'vencida' });
    const con = ctl.expectOne((p) => p.url === `${P}/ordenes`);
    expect(con.request.params.get('sucursalId')).toBe('suc-b');
    expect(con.request.params.get('estado')).toBe('vencida');
    con.flush({ elementos: [] });
  });

  it('mutación 3: los rechazos llegan como error con su texto, no como éxito', async () => {
    const { s, ctl } = montar();
    const c = s.cancelar('o-1');
    ctl
      .expectOne(`${P}/ordenes/o-1`)
      .flush(
        { codigo: 'syn.orden.transicion_invalida', mensaje: 'texto del servidor' },
        { status: 409, statusText: 'Conflict' },
      );
    const r1 = await c;
    expect(r1.ok).toBe(false);
    if (!r1.ok) expect(r1.error.mensaje).toContain('ya no se puede cancelar');

    const o = s.ordenes({ estado: 'rara' });
    ctl
      .expectOne((p) => p.url === `${P}/ordenes`)
      .flush(
        { codigo: 'syn.orden.estado_no_valido', mensaje: 'x' },
        { status: 422, statusText: 'x' },
      );
    const r2 = await o;
    expect(r2.ok).toBe(false);
    if (!r2.ok) expect(r2.error.mensaje).toBe('El estado elegido para filtrar no es válido.');

    const d = s.ordenar('pc-1', 'suspender');
    ctl
      .expectOne(`${P}/pcs/pc-1/suspender`)
      .flush(
        { codigo: 'otro.codigo', mensaje: 'Mensaje propio' },
        { status: 409, statusText: 'x' },
      );
    const r3 = await d;
    expect(r3.ok).toBe(false);
    if (!r3.ok)
      expect(r3.error).toEqual({ estado: 409, codigo: 'otro.codigo', mensaje: 'Mensaje propio' });
  });
});
