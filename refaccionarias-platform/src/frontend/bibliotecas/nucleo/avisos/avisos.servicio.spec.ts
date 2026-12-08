import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { configurar } from '../../../aplicacion/src/pruebas/aplicacion';
import { AvisosServicio } from './avisos.servicio';
import { ContadorDeAvisosServicio } from './contador.servicio';

const BASE = '/api/v1/core/avisos';

describe('AvisosServicio (SPEC-CORE-003 §5)', () => {
  let ctl: HttpTestingController;
  beforeEach(() => {
    ctl = configurar();
  });
  afterEach(() => ctl.verify());

  it('BR-CORE-001: listar manda solo página, tamaño y filtros; nada de empresa ni sucursal', async () => {
    const p = TestBed.inject(AvisosServicio).listar({ pagina: 1, tamano: 20, leido: false });
    const r = ctl.expectOne((q) => q.url === BASE);
    expect(r.request.params.keys().sort()).toEqual(['leido', 'pagina', 'tamano']);
    expect(r.request.params.get('leido')).toBe('false');
    r.flush({ datos: [], pagina: 1, tamano: 20, total: 0 });
    expect((await p).ok).toBe(true);
  });

  it('CP-AV-202: marcar leído y leer todos llevan Idempotency-Key y no llevan cuerpo', async () => {
    const s = TestBed.inject(AvisosServicio);
    const a = s.marcarLeido('a-1', 'clave-1');
    const r1 = ctl.expectOne(`${BASE}/a-1/leer`);
    expect(r1.request.method).toBe('POST');
    expect(r1.request.headers.get('Idempotency-Key')).toBe('clave-1');
    expect(r1.request.body).toBeNull();
    r1.flush(null, { status: 204, statusText: 'No Content' });
    await a;
    const b = s.leerTodos('clave-2');
    const r2 = ctl.expectOne(`${BASE}/leer-todos`);
    expect(r2.request.headers.get('Idempotency-Key')).toBe('clave-2');
    r2.flush(null, { status: 204, statusText: 'No Content' });
    expect((await b).ok).toBe(true);
  });

  it('CP-AV-202: 404 core.no_existe se traduce', async () => {
    const p = TestBed.inject(AvisosServicio).marcarLeido('x');
    ctl
      .expectOne(`${BASE}/x/leer`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    const r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) expect(r.error.codigo).toBe('core.no_existe');
  });

  it('el contador toma noLeidos del servidor, conserva el último ante un error y no lo pisa una respuesta vieja', async () => {
    const c = TestBed.inject(ContadorDeAvisosServicio);
    const vieja = c.refrescar();
    const nueva = c.refrescar();
    const [rv, rn] = ctl.match(`${BASE}/resumen`);
    rn.flush({ noLeidos: 3, criticosNoLeidos: 1 });
    await nueva;
    rv.flush({ noLeidos: 9, criticosNoLeidos: 9 });
    await vieja;
    expect(c.resumen()).toEqual({ noLeidos: 3, criticosNoLeidos: 1 });
    const falla = c.refrescar();
    ctl.expectOne(`${BASE}/resumen`).flush(null, { status: 500, statusText: 'x' });
    await falla;
    expect(c.resumen()?.noLeidos).toBe(3);
  });
});
