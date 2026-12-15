import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { RevisionesServicio } from './revisiones.servicio';

const P = '/api/v1/portal';

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return {
    s: TestBed.inject(RevisionesServicio),
    ctl: TestBed.inject(HttpTestingController),
  };
}

describe('Portal: servicio de la cola de revisión (IT-665; SPEC-SYN-003 §6)', () => {
  it('mutación 5: sin filtros no manda parámetros; con ellos, los dos', async () => {
    const { s, ctl } = montar();
    void s.listar({});
    const sin = ctl.expectOne(`${P}/revisiones`);
    expect(sin.request.params.keys()).toEqual([]);
    sin.flush({ elementos: [] });

    const r = s.listar({ sucursalId: 's-1', motivo: 'falta' });
    const con = ctl.expectOne((p) => p.url === `${P}/revisiones`);
    expect(con.request.params.get('sucursalId')).toBe('s-1');
    expect(con.request.params.get('motivo')).toBe('falta');
    con.flush({ elementos: [] });
    expect(await r).toEqual({ ok: true, valor: [] });
  });

  it('mutación 2: cada acción a su ruta con su cuerpo exacto', () => {
    const { s, ctl } = montar();
    void s.reintentar('r-1', 'una nota');
    const re = ctl.expectOne(`${P}/revisiones/r-1/reintentar`);
    expect(re.request.method).toBe('POST');
    expect(re.request.body).toEqual({ nota: 'una nota' });
    void s.descartar('r-2', 'otra nota');
    const de = ctl.expectOne(`${P}/revisiones/r-2/resolver`);
    expect(de.request.method).toBe('POST');
    expect(de.request.body).toEqual({ resolucion: 'descartar', nota: 'otra nota' });
  });

  it('mutación 3: un rechazo nunca es `ok` y conserva el texto del servidor', async () => {
    const { s, ctl } = montar();
    const r = s.descartar('r-1', 'nota');
    ctl
      .expectOne(`${P}/revisiones/r-1/resolver`)
      .flush(
        { codigo: 'syn.revision.no_descartable', mensaje: 'Regla ficticia del servidor.' },
        { status: 422, statusText: 'x' },
      );
    expect(await r).toEqual({
      ok: false,
      error: {
        estado: 422,
        codigo: 'syn.revision.no_descartable',
        mensaje: 'Regla ficticia del servidor.',
      },
    });
  });
});
