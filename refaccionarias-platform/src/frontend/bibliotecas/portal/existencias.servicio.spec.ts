import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ExistenciasServicio } from './existencias.servicio';
import { MENSAJE_SIN_RED } from './portal.mensajes';

const P = '/api/v1/portal/existencias';

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return { s: TestBed.inject(ExistenciasServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Portal: servicio de existencias en red (IT-744; contrato IT-741)', () => {
  it('IT744_1: solo van los filtros llenos, codificados y en orden', async () => {
    const { s, ctl } = montar();
    const r = s.buscar({
      q: 'a&b=c+d',
      empresaId: '',
      sucursalId: undefined,
      pagina: 2,
      tamano: 50,
    });
    const c = ctl.expectOne(`${P}?q=a%26b%3Dc%2Bd&pagina=2&tamano=50`);
    expect(c.request.method).toBe('GET');
    expect(c.request.headers.has('Idempotency-Key')).toBe(false);
    c.flush({ datos: [], pagina: 2, tamano: 50, total: 0 });
    expect(await r).toEqual({ ok: true, valor: { datos: [], pagina: 2, tamano: 50, total: 0 } });
  });

  it('IT744_2: 403, 404, 422 con campo q y error de red se traducen sin lanzar', async () => {
    const { s, ctl } = montar();
    const filtro = { q: 'ba', pagina: 1, tamano: 50 };
    const pedir = async (estado: number, cuerpo: object | null) => {
      const r = s.buscar(filtro);
      ctl.expectOne((p) => p.url.startsWith(P)).flush(cuerpo, { status: estado, statusText: 'x' });
      return r;
    };
    const r403 = await pedir(403, { codigo: 'core.permiso.denegado', mensaje: 'Sin permiso.' });
    expect(r403.ok === false && r403.error.codigo).toBe('core.permiso.denegado');
    const r404 = await pedir(404, { codigo: 'core.no_existe', mensaje: 'No existe.' });
    expect(r404.ok === false && r404.error.codigo).toBe('core.no_existe');
    const r422 = await pedir(422, {
      codigo: 'core.datos_invalidos',
      mensaje: 'Datos.',
      detalle: [{ campo: 'q', mensaje: 'Escriba más texto.' }],
    });
    expect(r422.ok === false && r422.error.campos).toEqual({ q: 'Escriba más texto.' });
    const promesa = s.buscar(filtro);
    ctl.expectOne((p) => p.url.startsWith(P)).error(new ProgressEvent('error'));
    const red = await promesa;
    expect(red.ok === false && red.error.estado).toBe(0);
    expect(red.ok === false && red.error.mensaje).toBe(MENSAJE_SIN_RED);
  });

  it('IT744_3: con 200 devuelve los datos tal cual; un disponible nulo sigue nulo', async () => {
    const { s, ctl } = montar();
    const r = s.buscar({ q: 'ba', pagina: 1, tamano: 50 });
    const cuerpo = {
      datos: [
        {
          conceptoId: 'c-1',
          codigo: 'BAL-01',
          nombre: 'Balata ficticia',
          sucursales: [
            {
              sucursalId: 's-1',
              nombre: 'Norte',
              disponible: null,
              hayExistencia: true,
              actualizadoEn: '2026-12-21T10:00:00Z',
            },
          ],
        },
      ],
      pagina: 1,
      tamano: 50,
      total: 1,
    };
    ctl.expectOne((p) => p.url.startsWith(P)).flush(cuerpo);
    const ok = await r;
    expect(ok.ok && ok.valor.datos[0].sucursales[0].disponible).toBeNull();
    expect(ok).toEqual({ ok: true, valor: cuerpo });
  });
});
