import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { FactoresServicio } from './factores.servicio';

const P = '/api/v1/portal/yo/factores';

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return { s: TestBed.inject(FactoresServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Portal: servicio de factores (IT-915; contrato IT-805)', () => {
  it('AC-1: las cuatro rutas con sus literales y cuerpos', async () => {
    const { s, ctl } = montar();
    const l = s.listar();
    const cl = ctl.expectOne(P);
    expect(cl.request.method).toBe('GET');
    cl.flush([]);
    expect(await l).toEqual({ ok: true, valor: [] });

    const a = s.agregar('Teléfono');
    const ca = ctl.expectOne(P);
    expect(ca.request.method).toBe('POST');
    expect(ca.request.body).toEqual({ nombre: 'Teléfono' });
    ca.flush(
      { id: 'f-1', secreto: 'AAAA', enlace: 'otpauth://totp/x' },
      { status: 201, statusText: 'Created' },
    );
    expect((await a).ok).toBe(true);

    const c = s.confirmar('f-1', '123456');
    const cc = ctl.expectOne(`${P}/f-1/confirmar`);
    expect(cc.request.method).toBe('POST');
    expect(cc.request.body).toEqual({ codigo: '123456' });
    cc.flush({ id: 'f-1' });
    await c;

    const q = s.quitar('f-1');
    const cq = ctl.expectOne(`${P}/f-1`);
    expect(cq.request.method).toBe('DELETE');
    cq.flush(null, { status: 204, statusText: 'No Content' });
    expect(await q).toEqual({ ok: true, valor: null });
    for (const req of [cl, ca, cc, cq])
      expect(req.request.headers.has('Idempotency-Key')).toBe(false);
  });

  it.each([
    [422, 'portal.factor.tope', 'máximo de factores'],
    [409, 'portal.factor.ya_confirmado', 'ya estaba confirmado'],
    [409, 'portal.factor.ultimo', 'último factor confirmado'],
    [403, 'portal.sesion.confirmar', 'repetir tu segundo factor'],
    [422, 'portal.segundo_factor.codigo_no_valido', 'no es válido'],
  ])('AC-2: %s %s con mensaje propio', async (estado, codigo, texto) => {
    const { s, ctl } = montar();
    const r = s.quitar('f-1');
    ctl.expectOne(`${P}/f-1`).flush({ codigo, mensaje: 'x' }, { status: estado, statusText: 'x' });
    const v = await r;
    expect(v.ok === false && v.error.codigo).toBe(codigo);
    expect(v.ok === false && v.error.mensaje).toContain(texto);
  });

  it('AC-2: 422 de nombre llega en su campo', async () => {
    const { s, ctl } = montar();
    const r = s.agregar('');
    ctl.expectOne(P).flush(
      {
        codigo: 'core.datos_invalidos',
        mensaje: 'Datos.',
        detalle: [{ campo: 'nombre', mensaje: 'Repetido.' }],
      },
      { status: 422, statusText: 'x' },
    );
    const v = await r;
    expect(v.ok === false && v.error.campos).toEqual({ nombre: 'Repetido.' });
  });
});
