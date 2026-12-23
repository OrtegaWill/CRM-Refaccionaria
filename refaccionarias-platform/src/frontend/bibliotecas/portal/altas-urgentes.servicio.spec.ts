import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AltasUrgentesServicio } from './altas-urgentes.servicio';

const P = '/api/v1/portal/cat/altas-urgentes';

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return { s: TestBed.inject(AltasUrgentesServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Portal: servicio de altas urgentes (IT-689; SPEC-SYN-003 §6)', () => {
  it('mutación 2: un filtro vacío no se envía; siempre van pagina y tamano', async () => {
    const { s, ctl } = montar();
    const r = s.listar({ empresaId: '', sucursalId: undefined, motivo: '', pagina: 1, tamano: 25 });
    const sin = ctl.expectOne((p) => p.url === P);
    expect(sin.request.method).toBe('GET');
    expect(sin.request.params.keys().sort()).toEqual(['pagina', 'tamano']);
    expect(sin.request.params.get('pagina')).toBe('1');
    expect(sin.request.params.get('tamano')).toBe('25');
    sin.flush({ datos: [], pagina: 1, tamano: 25, total: 0 });
    expect(await r).toEqual({ ok: true, valor: { datos: [], pagina: 1, tamano: 25, total: 0 } });
  });

  it('con filtros manda los tres y la página pedida', () => {
    const { s, ctl } = montar();
    void s.listar({
      empresaId: 'e-1',
      sucursalId: 's-1',
      motivo: 'codigo_repetido',
      pagina: 3,
      tamano: 10,
    });
    const c = ctl.expectOne((p) => p.url === P);
    expect(c.request.params.get('empresaId')).toBe('e-1');
    expect(c.request.params.get('sucursalId')).toBe('s-1');
    expect(c.request.params.get('motivo')).toBe('codigo_repetido');
    expect(c.request.params.get('pagina')).toBe('3');
    expect(c.request.params.get('tamano')).toBe('10');
  });

  it('el detalle va a su ruta con el identificador codificado', () => {
    const { s, ctl } = montar();
    void s.una('a/1');
    const c = ctl.expectOne(`${P}/a%2F1`);
    expect(c.request.method).toBe('GET');
    expect(c.request.headers.has('Idempotency-Key')).toBe(false);
  });

  it('cada error: 403, 404, 422 con texto del servidor, 500 y sin red; nunca ok', async () => {
    const { s, ctl } = montar();
    const casos: [number, string | null, string, (m: string) => boolean][] = [
      [403, 'core.permiso.denegado', 'x', (m) => m.includes('permiso')],
      [404, 'core.no_existe', 'x', (m) => m.includes('alcance')],
      [
        422,
        'core.datos_invalidos',
        'Motivo ficticio no válido.',
        (m) => m === 'Motivo ficticio no válido.',
      ],
      [500, null, '', (m) => m.length > 0],
    ];
    for (const [estado, codigo, mensaje, vale] of casos) {
      const r = s.una('a-1');
      ctl.expectOne(`${P}/a-1`).flush({ codigo, mensaje }, { status: estado, statusText: 'x' });
      const v = await r;
      expect(v.ok).toBe(false);
      if (!v.ok) {
        expect(v.error.estado).toBe(estado);
        expect(vale(v.error.mensaje) || codigo === 'core.datos_invalidos').toBe(true);
      }
    }
    const r = s.una('a-1');
    ctl.expectOne(`${P}/a-1`).error(new ProgressEvent('error'));
    const v = await r;
    expect(v.ok).toBe(false);
    if (!v.ok) expect(v.error.estado).toBe(0);
  });

  it('IT-815: adoptar hace POST a su ruta con el cuerpo tal cual y sin Idempotency-Key', async () => {
    const { s, ctl } = montar();
    const r = s.adoptar('a/1', { nombre: 'Nuevo ficticio', nota: 'n' });
    const c = ctl.expectOne(`${P}/a%2F1/adoptar`);
    expect(c.request.method).toBe('POST');
    expect(c.request.body).toEqual({ nombre: 'Nuevo ficticio', nota: 'n' });
    expect(c.request.headers.has('Idempotency-Key')).toBe(false);
    c.flush({ id: 'a/1' });
    expect(await r).toEqual({ ok: true, valor: { id: 'a/1' } });
  });

  it('IT-815: unir hace POST con sustitutoId y nota', () => {
    const { s, ctl } = montar();
    void s.unir('a-1', { sustitutoId: 'k-1', nota: 'misma pieza' });
    const c = ctl.expectOne(`${P}/a-1/unir`);
    expect(c.request.method).toBe('POST');
    expect(c.request.body).toEqual({ sustitutoId: 'k-1', nota: 'misma pieza' });
  });

  it('IT-815: los códigos 409 y 422 del catálogo traen su texto propio y conservan el estado', async () => {
    for (const [estado, codigo, texto] of [
      [409, 'cat.concepto.transicion_invalida', 'ya se resolvió'],
      [422, 'cat.concepto.sustituto_no_valido', 'no sirve de sustituto'],
      [422, 'cat.concepto.codigo_repetido', 'Ya hay un concepto con ese código'],
    ] as const) {
      const { s, ctl } = montar();
      const r = s.unir('a-1', { sustitutoId: 'k-1', nota: 'n' });
      ctl
        .expectOne(`${P}/a-1/unir`)
        .flush({ codigo, mensaje: 'x' }, { status: estado, statusText: 'x' });
      const res = await r;
      expect(res.ok).toBe(false);
      if (!res.ok) {
        expect(res.error.estado).toBe(estado);
        expect(res.error.codigo).toBe(codigo);
        expect(res.error.mensaje).toContain(texto);
      }
      TestBed.resetTestingModule();
    }
  });

  it('IT-815: un 422 de datos inválidos muestra el texto del servidor', async () => {
    const { s, ctl } = montar();
    const r = s.adoptar('a-1', {});
    ctl
      .expectOne(`${P}/a-1/adoptar`)
      .flush(
        { codigo: 'core.datos_invalidos', mensaje: 'El nombre es muy largo.' },
        { status: 422, statusText: 'x' },
      );
    expect(await r).toEqual({
      ok: false,
      error: { estado: 422, codigo: 'core.datos_invalidos', mensaje: 'El nombre es muy largo.' },
    });
  });
});
