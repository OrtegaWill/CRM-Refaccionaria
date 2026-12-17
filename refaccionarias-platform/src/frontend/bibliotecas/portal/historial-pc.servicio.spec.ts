import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { HistorialPcServicio } from './historial-pc.servicio';

const URL = '/api/v1/portal/pcs/pc-1/historial';

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return { s: TestBed.inject(HistorialPcServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Portal: servicio del historial de PC (IT-698; SPEC-SYN-003 §6)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('mutación 1: la primera página manda tamano y NO antesDe', () => {
    const { s, ctl } = montar();
    void s.pagina('pc-1');
    const p = ctl.expectOne((r) => r.url === URL);
    expect(p.request.method).toBe('GET');
    expect(p.request.params.get('tamano')).toBe('50');
    expect(p.request.params.has('antesDe')).toBe(false);
    p.flush({ elementos: [], siguiente: null });
  });

  it('mutación 1: un cursor vacío tampoco se manda', () => {
    const { s, ctl } = montar();
    void s.pagina('pc-1', '');
    const p = ctl.expectOne((r) => r.url === URL);
    expect(p.request.params.has('antesDe')).toBe(false);
    p.flush({ elementos: [], siguiente: null });
  });

  it('mutación 2: el cursor se manda tal cual lo dio el servidor', () => {
    const { s, ctl } = montar();
    void s.pagina('pc-1', 'opaco+/=abc');
    const p = ctl.expectOne((r) => r.url === URL);
    expect(p.request.params.get('antesDe')).toBe('opaco+/=abc');
    p.flush({ elementos: [], siguiente: null });
  });

  it('mutación 3: tamano nunca pasa de 200', () => {
    const { s, ctl } = montar();
    void s.pagina('pc-1', null, 5000);
    const p = ctl.expectOne((r) => r.url === URL);
    expect(p.request.params.get('tamano')).toBe('200');
    p.flush({ elementos: [], siguiente: null });
  });

  it('mutación 7: los elementos salen de `elementos`', async () => {
    const { s, ctl } = montar();
    const r = s.pagina('pc-1');
    ctl.expectOne((q) => q.url === URL).flush({ elementos: [{ id: 'e-1' }], siguiente: 'x' });
    const v = await r;
    expect(v.ok && v.valor.elementos.map((e) => e.id)).toEqual(['e-1']);
    expect(v.ok && v.valor.siguiente).toBe('x');
  });

  it('mutación 5: 403, 404, 422 y 5xx llegan como error, no como página vacía', async () => {
    const { s, ctl } = montar();
    for (const [estado, texto] of [
      [403, 'No tienes permiso para ver el historial'],
      [404, 'Ya no existe o no está a su alcance'],
      [422, 'datos mal'],
      [500, 'El portal no pudo responder'],
    ] as const) {
      const r = s.pagina('pc-1');
      ctl
        .expectOne((q) => q.url === URL)
        .flush(
          { codigo: 'syn.datos_invalidos', mensaje: 'datos mal' },
          { status: estado, statusText: 'x' },
        );
      const v = await r;
      expect(v.ok).toBe(false);
      expect(!v.ok && v.error.estado).toBe(estado);
      expect(!v.ok && v.error.mensaje).toContain(texto);
    }
  });
});
