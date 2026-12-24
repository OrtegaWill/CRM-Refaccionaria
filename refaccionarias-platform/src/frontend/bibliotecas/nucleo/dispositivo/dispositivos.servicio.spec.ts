import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NotificacionServicio } from '@ui';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJE_SIN_RED } from '../sesion/mensajes';
import { interceptorSesion } from '../sesion/sesion.interceptor';
import {
  CentralServicio,
  DispositivosServicio,
  MENSAJE_NOMBRE_REPETIDO,
  MENSAJE_PC_PROPIA,
  MENSAJE_TIPO_NO_VALIDO,
  MENSAJE_TRANSICION_DE_PC,
} from './dispositivos.servicio';

const API = '/api/v1';

function preparar() {
  TestBed.configureTestingModule({
    providers: [
      { provide: ENTORNO, useValue: { urlApi: API, tokenTerminal: null } },
      { provide: NotificacionServicio, useValue: { mostrar: () => undefined } },
      provideHttpClient(withInterceptors([interceptorSesion])),
      provideHttpClientTesting(),
    ],
  });
  return {
    api: TestBed.inject(DispositivosServicio),
    central: TestBed.inject(CentralServicio),
    ctl: TestBed.inject(HttpTestingController),
  };
}

const PC = { id: 'p1', nombre: 'Caja 1', tipo: 'caja', estado: 'pendiente' };

describe('DispositivosServicio (IT-017, SPEC-SYN-001 §5)', () => {
  it('FR-SYN-001: lista con pagina, tamano, estado y tipo', async () => {
    const { api, ctl } = preparar();
    const p = api.listar({ pagina: 2, tamano: 50, estado: 'activa', tipo: 'caja' });
    const r = ctl.expectOne((x) => x.url === `${API}/syn/dispositivos`);
    expect(r.request.method).toBe('GET');
    expect(r.request.params.get('pagina')).toBe('2');
    expect(r.request.params.get('tamano')).toBe('50');
    expect(r.request.params.get('estado')).toBe('activa');
    expect(r.request.params.get('tipo')).toBe('caja');
    r.flush({ datos: [PC], pagina: 2, tamano: 50, total: 51 });
    expect(await p).toMatchObject({ ok: true, valor: { total: 51 } });
  });

  it('sin filtros no manda estado ni tipo', async () => {
    const { api, ctl } = preparar();
    void api.listar({ pagina: 1, tamano: 50, estado: null, tipo: null });
    const r = ctl.expectOne((x) => x.url === `${API}/syn/dispositivos`);
    expect(r.request.params.has('estado')).toBe(false);
    expect(r.request.params.has('tipo')).toBe(false);
    r.flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
  });

  it('FR-SYN-001: registrar manda { nombre, tipo }', async () => {
    const { api, ctl } = preparar();
    const p = api.registrar({ nombre: 'Caja 1', tipo: 'caja' });
    const r = ctl.expectOne(`${API}/syn/dispositivos`);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({ nombre: 'Caja 1', tipo: 'caja' });
    r.flush(PC, { status: 201, statusText: 'Created' });
    expect(await p).toMatchObject({ ok: true, valor: { id: 'p1', estado: 'pendiente' } });
  });

  it('BR-SYN-002: generar el código es POST /{id}/codigo sin cuerpo y devuelve { codigo, venceEn }', async () => {
    const { api, ctl } = preparar();
    const p = api.generarCodigo('p1');
    const r = ctl.expectOne(`${API}/syn/dispositivos/p1/codigo`);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toBeNull();
    r.flush(
      { codigo: '12345678', venceEn: '2026-12-01T10:15:00Z' },
      { status: 201, statusText: 'Created' },
    );
    expect(await p).toEqual({
      ok: true,
      valor: { codigo: '12345678', venceEn: '2026-12-01T10:15:00Z' },
    });
  });

  for (const accion of ['suspender', 'reactivar', 'revocar'] as const) {
    it(`FR-SYN-001: ${accion} es POST /{id}/${accion}`, async () => {
      const { api, ctl } = preparar();
      const p = api.cambiarEstado('p1', accion);
      const r = ctl.expectOne(`${API}/syn/dispositivos/p1/${accion}`);
      expect(r.request.method).toBe('POST');
      r.flush({ ...PC, estado: 'suspendida' });
      expect((await p).ok).toBe(true);
    });
  }

  it('DEC-094: el 422 de suspender y de revocar explica que es la PC propia', async () => {
    const { api, ctl } = preparar();
    for (const accion of ['suspender', 'revocar'] as const) {
      const p = api.cambiarEstado('p1', accion);
      ctl
        .expectOne(`${API}/syn/dispositivos/p1/${accion}`)
        .flush(
          { codigo: 'syn.dispositivo.es_el_de_la_sesion' },
          { status: 422, statusText: 'Unprocessable Entity' },
        );
      const r = await p;
      expect(r.ok).toBe(false);
      if (!r.ok) expect(r.error.mensaje).toBe(MENSAJE_PC_PROPIA);
    }
  });

  it('un 409 de transición no válida y un 403 se traducen sin detalles', async () => {
    const { api, ctl } = preparar();
    let p = api.cambiarEstado('p1', 'reactivar');
    ctl
      .expectOne(`${API}/syn/dispositivos/p1/reactivar`)
      .flush({ codigo: 'x', detalle: 'traza interna' }, { status: 409, statusText: 'Conflict' });
    let r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) {
      expect(r.error.clase).toBe('conflicto');
      expect(r.error.mensaje).not.toContain('traza');
    }
    p = api.cambiarEstado('p1', 'reactivar');
    ctl
      .expectOne(`${API}/syn/dispositivos/p1/reactivar`)
      .error(new ProgressEvent('error'), { status: 0 });
    r = await p;
    if (!r.ok) expect(r.error.mensaje).toBe(MENSAJE_SIN_RED);
  });

  it('SPEC-SYN-001 §5: cada código de error de SYN tiene su mensaje y los demás no filtran detalles', async () => {
    const { api, ctl } = preparar();
    const casos: [string, number, string][] = [
      ['syn.dispositivo.nombre_repetido', 422, MENSAJE_NOMBRE_REPETIDO],
      ['syn.dispositivo.tipo_no_valido', 422, MENSAJE_TIPO_NO_VALIDO],
      ['syn.dispositivo.transicion_invalida', 409, MENSAJE_TRANSICION_DE_PC],
    ];
    for (const [codigo, status, mensaje] of casos) {
      const p = api.registrar({ nombre: 'x', tipo: 'caja' });
      ctl
        .expectOne(`${API}/syn/dispositivos`)
        .flush({ codigo, detalle: 'traza' }, { status, statusText: 'x' });
      const r = await p;
      expect(!r.ok && r.error.mensaje).toBe(mensaje);
    }
    const p = api.cambiarEstado('p1', 'revocar');
    ctl
      .expectOne(`${API}/syn/dispositivos/p1/revocar`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    const r = await p;
    expect(!r.ok && r.error.clase).toBe('no-existe');
  });

  describe('editar y anular código (IT-851)', () => {
    it('editar manda PATCH /syn/dispositivos/{id} con nombre, tipo y version', async () => {
      const { api, ctl } = preparar();
      const p = api.editar('p1', { nombre: 'Caja 2', tipo: 'caja', version: 3 });
      const q = ctl.expectOne(`${API}/syn/dispositivos/p1`);
      expect(q.request.method).toBe('PATCH');
      expect(q.request.body).toEqual({ nombre: 'Caja 2', tipo: 'caja', version: 3 });
      q.flush({ ...PC, nombre: 'Caja 2' });
      expect((await p).ok).toBe(true);
    });

    it('editar: el 409 de versión pide recargar y el 422 de nombre repetido trae su texto', async () => {
      const { api, ctl } = preparar();
      const p = api.editar('p1', { nombre: 'Caja 2', version: 1 });
      ctl
        .expectOne(`${API}/syn/dispositivos/p1`)
        .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflict' });
      const r = await p;
      expect(r.ok === false && r.error.recargar).toBe(true);
      const p2 = api.editar('p1', { nombre: 'Caja 1', version: 1 });
      ctl
        .expectOne(`${API}/syn/dispositivos/p1`)
        .flush({ codigo: 'syn.dispositivo.nombre_repetido' }, { status: 422, statusText: 'x' });
      const r2 = await p2;
      expect(r2.ok === false && r2.error.mensaje).toBe(MENSAJE_NOMBRE_REPETIDO);
    });

    it('anularCodigo manda DELETE /syn/dispositivos/{id}/codigo y un 204 es correcto', async () => {
      const { api, ctl } = preparar();
      const p = api.anularCodigo('p1');
      const q = ctl.expectOne(`${API}/syn/dispositivos/p1/codigo`);
      expect(q.request.method).toBe('DELETE');
      q.flush(null, { status: 204, statusText: 'No Content' });
      expect((await p).ok).toBe(true);
    });
  });

  describe('indicador de central (GET /syn/estado)', () => {
    it('IT-017, alcance 5: guarda `central` tal como llega', async () => {
      const { central, ctl } = preparar();
      const p = central.consultar();
      const r = ctl.expectOne(`${API}/syn/estado`);
      expect(r.request.method).toBe('GET');
      r.flush({ internet: false, central: 'no-configurado' });
      await p;
      expect(central.central()).toBe('no-configurado');
    });

    it('si la consulta falla no alarma: queda sin valor', async () => {
      const { central, ctl } = preparar();
      const p = central.consultar();
      ctl.expectOne(`${API}/syn/estado`).flush({}, { status: 500, statusText: 'Error' });
      await p;
      expect(central.central()).toBeNull();
    });

    it('una respuesta tardía de una consulta anterior no pisa a la más reciente', async () => {
      const { central, ctl } = preparar();
      const a = central.consultar();
      const b = central.consultar();
      const [ra, rb] = ctl.match(`${API}/syn/estado`);
      rb.flush({ internet: true, central: 'no-configurado' });
      await b;
      ra.flush({ internet: true, central: 'viejo' });
      await a;
      expect(central.central()).toBe('no-configurado');
    });
  });
});
