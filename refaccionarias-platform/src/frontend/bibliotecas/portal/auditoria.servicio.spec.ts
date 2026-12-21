import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuditoriaServicio } from './auditoria.servicio';

const P = '/api/v1/portal/auditoria';
const D = '2026-12-14T06%3A00%3A00.000Z';
const H = '2026-12-21T05%3A59%3A59.999Z';

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return { s: TestBed.inject(AuditoriaServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Portal: servicio de auditoría (IT-742; SPEC-SYN-003 §6)', () => {
  it('AC-1: solo van los filtros llenos, codificados', async () => {
    const { s, ctl } = montar();
    const r = s.listar({
      desde: '2026-12-14T06:00:00.000Z',
      hasta: '2026-12-21T05:59:59.999Z',
      empresaId: '',
      accion: 'a&b=c+d',
      pagina: 2,
      tamano: 50,
    });
    const c = ctl.expectOne(`${P}?desde=${D}&hasta=${H}&accion=a%26b%3Dc%2Bd&pagina=2&tamano=50`);
    expect(c.request.method).toBe('GET');
    expect(c.request.headers.has('Idempotency-Key')).toBe(false);
    c.flush({ datos: [], pagina: 2, tamano: 50, total: 0 });
    expect(await r).toEqual({ ok: true, valor: { datos: [], pagina: 2, tamano: 50, total: 0 } });
  });

  it('AC-1: con todos los filtros van en su orden', () => {
    const { s, ctl } = montar();
    void s.listar({
      desde: '2026-12-14T06:00:00.000Z',
      hasta: '2026-12-21T05:59:59.999Z',
      empresaId: 'e-1',
      sucursalId: 's-1',
      usuarioId: 'u-1',
      entidad: 'venta',
      entidadId: 'v-1',
      accion: 'crear',
      pagina: 1,
      tamano: 50,
    });
    ctl.expectOne(
      `${P}?empresaId=e-1&desde=${D}&hasta=${H}&sucursalId=s-1&usuarioId=u-1&entidad=venta&entidadId=v-1&accion=crear&pagina=1&tamano=50`,
    );
  });

  it('AC-1: 403, 404, 422 con campos, 500 y red se traducen sin lanzar', async () => {
    const { s, ctl } = montar();
    const filtro = { desde: 'a', hasta: 'b', pagina: 1, tamano: 50 };
    const pedir = async (estado: number, cuerpo: object | null) => {
      const r = s.listar(filtro);
      ctl.expectOne((p) => p.url.startsWith(P)).flush(cuerpo, { status: estado, statusText: 'x' });
      return r;
    };
    const r403 = await pedir(403, { codigo: 'core.permiso.denegado', mensaje: 'Sin permiso.' });
    expect(r403.ok === false && r403.error.estado === 403).toBe(true);
    expect(r403.ok === false && r403.error.codigo).toBe('core.permiso.denegado');
    const r404 = await pedir(404, { codigo: 'core.no_existe', mensaje: 'No existe.' });
    expect(r404.ok === false && r404.error.codigo).toBe('core.no_existe');
    const r422 = await pedir(422, {
      codigo: 'core.datos_invalidos',
      mensaje: 'Datos.',
      detalle: [{ campo: 'empresaId', mensaje: 'Indique la empresa.' }],
    });
    expect(r422.ok === false && r422.error.campos).toEqual({ empresaId: 'Indique la empresa.' });
    const r500 = await pedir(500, null);
    expect(r500.ok).toBe(false);
    const rr = s.listar(filtro);
    ctl.expectOne((p) => p.url.startsWith(P)).error(new ProgressEvent('error'));
    const red = await rr;
    expect(red.ok === false && red.error.estado).toBe(0);
  });
});
