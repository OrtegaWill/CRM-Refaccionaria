import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PoliticaDePreciosServicio } from './politica-de-precios.servicio';
import type {
  CategoriaDePrecio,
  ListaDePrecio,
  PoliticaDePrecioSucursal,
  PrecioDeSucursalConocido,
  PrecioFueraDePolitica,
} from './politica-de-precios.tipos';

const P = '/api/v1/portal/cat';
const POL = `${P}/politicas-precio-sucursal`;
const PRE = `${P}/precios-sucursal`;

/** Contrato de IT-702 e IT-703 con literales propios (L4): si un nombre cambia en los tipos, esto deja de compilar. */
const CONTRATO_POLITICA = {
  id: 'pol-1',
  listaPrecioId: 'lis-1',
  categoriaId: null,
  variacionMinPct: -7.5,
  variacionMaxPct: 12.25,
  activa: true,
  vigenteDesde: '2026-12-20T15:00:00Z',
  version: 3,
} satisfies PoliticaDePrecioSucursal;

const CONTRATO_PRECIO_CONOCIDO = {
  id: 'pre-1',
  sucursalId: 'suc-1',
  conceptoId: 'con-1',
  listaPrecioId: 'lis-1',
  importe: 410.5,
  vigenteDesde: '2026-12-10T12:00:00Z',
  vigenteHasta: null,
  estado: 'activo',
  motivo: 'Ajuste ficticio',
  concepto: { codigo: 'FIC-001', nombre: 'Pieza ficticia' },
  conocidoEn: '2026-12-11T09:30:00Z',
} satisfies PrecioDeSucursalConocido;

const CONTRATO_FUERA = {
  id: 'pre-2',
  conceptoId: 'con-2',
  listaPrecioId: 'lis-1',
  importe: 999,
  vigenteDesde: '2026-12-10T12:00:00Z',
  vigenteHasta: null,
  evaluadoEn: '2026-12-15T12:00:00Z',
  precioEmpresa: 500,
  rango: { minimo: 450, maximo: 560 },
  motivo: 'fueraDeRango',
  concepto: { codigo: 'FIC-002', nombre: 'Otra pieza ficticia' },
} satisfies PrecioFueraDePolitica;

const CONTRATO_LISTA = {
  id: 'lis-1',
  nombre: 'Mostrador ficticio',
  activa: true,
} satisfies ListaDePrecio;
const CONTRATO_CATEGORIA = {
  id: 'cat-1',
  nombre: 'Frenos ficticios',
  padreId: null,
} satisfies CategoriaDePrecio;

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return {
    s: TestBed.inject(PoliticaDePreciosServicio),
    ctl: TestBed.inject(HttpTestingController),
  };
}

describe('Portal: servicio de política de precios (IT-708; SPEC-CAT-002 §5 y §6)', () => {
  it('lista de políticas: parámetros exactos, sin vacíos; con lista y empresa los manda', async () => {
    const { s, ctl } = montar();
    const r = s.politicas({ empresaId: '', listaPrecioId: '', pagina: 1, tamano: 50 });
    const sin = ctl.expectOne((p) => p.url === POL);
    expect(sin.request.method).toBe('GET');
    expect(sin.request.params.keys().sort()).toEqual(['pagina', 'tamano']);
    sin.flush({ datos: [CONTRATO_POLITICA], pagina: 1, tamano: 50, total: 1 });
    expect(await r).toEqual({
      ok: true,
      valor: { datos: [CONTRATO_POLITICA], pagina: 1, tamano: 50, total: 1 },
    });
    void s.politicas({ empresaId: 'emp-9', listaPrecioId: 'lis-7', pagina: 2, tamano: 10 });
    const con = ctl.expectOne((p) => p.url === POL);
    expect(con.request.params.get('empresaId')).toBe('emp-9');
    expect(con.request.params.get('listaPrecioId')).toBe('lis-7');
    expect(con.request.params.get('pagina')).toBe('2');
    expect(con.request.params.get('tamano')).toBe('10');
    ctl.verify();
  });

  it('alta: PUT sin version, cuerpo exacto, sin Idempotency-Key', async () => {
    const { s, ctl } = montar();
    const r = s.fijar('emp-9', {
      listaPrecioId: 'lis-1',
      categoriaId: 'cat-1',
      variacionMinPct: -5,
      variacionMaxPct: 8.5,
      activa: true,
    });
    const c = ctl.expectOne((p) => p.url === POL);
    expect(c.request.method).toBe('PUT');
    expect(c.request.params.get('empresaId')).toBe('emp-9');
    expect(c.request.body).toEqual({
      listaPrecioId: 'lis-1',
      categoriaId: 'cat-1',
      variacionMinPct: -5,
      variacionMaxPct: 8.5,
      activa: true,
    });
    expect('version' in c.request.body).toBe(false);
    expect(c.request.headers.has('Idempotency-Key')).toBe(false);
    c.flush(CONTRATO_POLITICA);
    expect(await r).toEqual({ ok: true, valor: CONTRATO_POLITICA });
  });

  it('mutación 2: el cambio manda version; sin empresa no manda empresaId=', () => {
    const { s, ctl } = montar();
    void s.fijar(undefined, { listaPrecioId: 'lis-1', version: 3, variacionMaxPct: 15 });
    const c = ctl.expectOne((p) => p.url === POL);
    expect(c.request.params.keys()).toEqual([]);
    expect(c.request.body).toEqual({ listaPrecioId: 'lis-1', version: 3, variacionMaxPct: 15 });
  });

  it('mutación 6: sin sucursal no hay petición (ni sucursalId= vacío)', async () => {
    const { s, ctl } = montar();
    const pr = s.preciosConocidos({ sucursalId: '', pagina: 1, tamano: 25 });
    const pf = s.preciosFueraDePolitica({ sucursalId: '  ', pagina: 1, tamano: 25 });
    // Sin esperar antes: si saliera una petición, falla aquí y no por tiempo agotado.
    const salieron = ctl.match(() => true);
    for (const p of salieron) p.flush({ datos: [], pagina: 1, tamano: 25, total: 0 });
    expect(salieron.map((p) => p.request.urlWithParams)).toEqual([]);
    const r = await pr;
    const f = await pf;
    expect(r.ok).toBe(false);
    expect(f.ok).toBe(false);
    if (!r.ok) expect(r.error.campos?.['sucursalId']).toBe('Elige la sucursal.');
  });

  it('precios de sucursal: sucursal obligatoria; fueraDePolitica=true solo en la otra forma', async () => {
    const { s, ctl } = montar();
    const r = s.preciosConocidos({
      empresaId: 'emp-9',
      sucursalId: 'suc-1',
      pagina: 1,
      tamano: 25,
    });
    const a = ctl.expectOne((p) => p.url === PRE);
    expect(a.request.params.keys().sort()).toEqual(['empresaId', 'pagina', 'sucursalId', 'tamano']);
    expect(a.request.params.get('sucursalId')).toBe('suc-1');
    a.flush({ datos: [CONTRATO_PRECIO_CONOCIDO], pagina: 1, tamano: 25, total: 1 });
    const v = await r;
    expect(v.ok && v.valor.datos[0].conocidoEn).toBe('2026-12-11T09:30:00Z');
    const f = s.preciosFueraDePolitica({ sucursalId: 'suc-1', pagina: 2, tamano: 25 });
    const b = ctl.expectOne((p) => p.url === PRE);
    expect(b.request.params.get('fueraDePolitica')).toBe('true');
    expect(b.request.params.has('empresaId')).toBe(false);
    b.flush({ datos: [CONTRATO_FUERA], pagina: 2, tamano: 25, total: 26 });
    const w = await f;
    expect(w.ok && w.valor.datos[0].rango).toEqual({ minimo: 450, maximo: 560 });
  });

  it('listas y categorías: { datos } y empresaId solo si viene', async () => {
    const { s, ctl } = montar();
    const l = s.listas('emp-9');
    const c = s.categorias();
    const pl = ctl.expectOne((p) => p.url === `${P}/listas-precio`);
    expect(pl.request.params.get('empresaId')).toBe('emp-9');
    pl.flush({ datos: [CONTRATO_LISTA] });
    const pc = ctl.expectOne((p) => p.url === `${P}/categorias`);
    expect(pc.request.params.keys()).toEqual([]);
    pc.flush({ datos: [CONTRATO_CATEGORIA] });
    expect(await l).toEqual({ ok: true, valor: [CONTRATO_LISTA] });
    expect(await c).toEqual({ ok: true, valor: [CONTRATO_CATEGORIA] });
  });

  it('cada error: 403, 404, 409, 422 con detalle por campo, 500 y sin red; nunca ok', async () => {
    const { s, ctl } = montar();
    const cuerpo = { listaPrecioId: 'lis-1', version: 3, variacionMinPct: 1 };
    const casos: [
      number,
      string | null,
      object,
      (e: { mensaje: string; codigo?: string }) => boolean,
    ][] = [
      [403, 'core.permiso.denegado', {}, (e) => e.mensaje.includes('permiso')],
      [404, 'core.no_existe', {}, (e) => e.mensaje.includes('alcance')],
      [409, 'core.version_obsoleta', {}, (e) => e.mensaje.includes('Otra persona')],
      [500, null, {}, (e) => e.mensaje.length > 0],
    ];
    for (const [estado, codigo, extra, vale] of casos) {
      const r = s.fijar('emp-9', cuerpo);
      ctl
        .expectOne((p) => p.url === POL)
        .flush({ codigo, mensaje: 'x', ...extra }, { status: estado, statusText: 'x' });
      const v = await r;
      expect(v.ok).toBe(false);
      if (!v.ok) {
        expect(v.error.estado).toBe(estado);
        expect(v.error.codigo ?? null).toBe(codigo);
        expect(vale(v.error)).toBe(true);
      }
    }
    const r = s.fijar('emp-9', cuerpo);
    ctl
      .expectOne((p) => p.url === POL)
      .flush(
        {
          codigo: 'core.datos_invalidos',
          mensaje: 'Datos ficticios no válidos.',
          detalle: [
            {
              campo: 'variacionMinPct',
              mensaje: 'No baja de -100 ni pasa de la variación máxima.',
            },
          ],
        },
        { status: 422, statusText: 'x' },
      );
    const v = await r;
    expect(v.ok).toBe(false);
    if (!v.ok) {
      expect(v.error.mensaje).toBe('Datos ficticios no válidos.');
      expect(v.error.campos).toEqual({
        variacionMinPct: 'No baja de -100 ni pasa de la variación máxima.',
      });
    }
    const red = s.politicas({ pagina: 1, tamano: 50 });
    ctl.expectOne((p) => p.url === POL).error(new ProgressEvent('error'));
    const w = await red;
    expect(!w.ok && w.error.estado).toBe(0);
  });
});
