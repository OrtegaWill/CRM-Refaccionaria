import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { DispositivosEdicionServicio } from './dispositivos-edicion.servicio';
import { MENSAJE_NOMBRE_REPETIDO } from './dispositivos.servicio';

const API = '/api/v1';
const PC = { id: 'p1', nombre: 'Caja 1', tipo: 'caja', estado: 'activa' };

function preparar() {
  TestBed.configureTestingModule({
    providers: [
      { provide: ENTORNO, useValue: { urlApi: API, tokenTerminal: null } },
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });
  return {
    api: TestBed.inject(DispositivosEdicionServicio),
    ctl: TestBed.inject(HttpTestingController),
  };
}

describe('DispositivosEdicionServicio (IT-851)', () => {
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
