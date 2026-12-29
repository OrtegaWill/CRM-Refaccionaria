import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { InvitacionesServicio } from './invitaciones.servicio';

const P = '/api/v1/portal/invitaciones';

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return { s: TestBed.inject(InvitacionesServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Portal: servicio de invitaciones (IT-915; contrato IT-804)', () => {
  it('AC-1: GET con estado, pagina y tamano; un estado vacío no se envía', async () => {
    const { s, ctl } = montar();
    const r = s.listar({ estado: 'pendiente', pagina: 2, tamano: 25 });
    const c = ctl.expectOne(`${P}?estado=pendiente&pagina=2&tamano=25`);
    expect(c.request.method).toBe('GET');
    expect(c.request.headers.has('Idempotency-Key')).toBe(false);
    c.flush({ datos: [], pagina: 2, tamano: 25, total: 0 });
    expect(await r).toEqual({ ok: true, valor: { datos: [], pagina: 2, tamano: 25, total: 0 } });
    void s.listar({ estado: '', pagina: 1, tamano: 25 });
    ctl.expectOne(`${P}?pagina=1&tamano=25`);
  });

  it('AC-2: DELETE a /invitaciones/{id}, 204 es éxito', async () => {
    const { s, ctl } = montar();
    const r = s.cancelar('i/1');
    const c = ctl.expectOne(`${P}/i%2F1`);
    expect(c.request.method).toBe('DELETE');
    expect(c.request.headers.has('Idempotency-Key')).toBe(false);
    c.flush(null, { status: 204, statusText: 'No Content' });
    expect(await r).toEqual({ ok: true, valor: null });
  });

  it.each([
    [409, 'portal.invitacion.usada', 'ya se usó'],
    [403, 'portal.sesion.confirmar', 'repetir tu segundo factor'],
    [403, 'core.permiso.denegado', 'No tienes permiso'],
    [404, 'core.no_existe', 'Ya no existe'],
  ])('AC-2: %s %s se traduce por su código con mensaje propio', async (estado, codigo, texto) => {
    const { s, ctl } = montar();
    const r = s.cancelar('i-1');
    ctl.expectOne(`${P}/i-1`).flush({ codigo, mensaje: 'x' }, { status: estado, statusText: 'x' });
    const v = await r;
    expect(v.ok).toBe(false);
    if (!v.ok) {
      expect(v.error.codigo).toBe(codigo);
      expect(v.error.mensaje).toContain(texto);
    }
  });

  it('AC-1: sin red y 500 no lanzan', async () => {
    const { s, ctl } = montar();
    const a = s.listar({ pagina: 1, tamano: 25 });
    ctl.expectOne((p) => p.url.startsWith(P)).error(new ProgressEvent('error'));
    const ra = await a;
    expect(ra.ok === false && ra.error.estado).toBe(0);
    const b = s.listar({ pagina: 1, tamano: 25 });
    ctl.expectOne((p) => p.url.startsWith(P)).flush(null, { status: 500, statusText: 'x' });
    expect((await b).ok).toBe(false);
  });
});
