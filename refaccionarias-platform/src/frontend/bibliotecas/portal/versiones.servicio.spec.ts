import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { VersionesServicio } from './versiones.servicio';
import type {
  DiferenciasDelBorrador,
  PaginaDeVersiones,
  SucursalesDeVersion,
} from './versiones.tipos';

const P = '/api/v1/portal/versiones';

/** Literales propios del contrato de IT-688 (L4); `satisfies` falla al compilar si el tipo y el contrato difieren. */
const CONTRATO_PAGINA = {
  datos: [
    {
      numero: 7,
      nota: 'Nota ficticia',
      tamano: 2048,
      restauradaDe: null,
      publicadaEn: '2026-12-14T16:00:00Z',
      publicadaPor: 'u-1',
    },
  ],
  pagina: 1,
  tamano: 25,
  total: 1,
} satisfies PaginaDeVersiones;

const CONTRATO_DIFERENCIAS = {
  ambito: 'empresa',
  empresaId: 'e-1',
  huellaDelBorrador: 'h-1',
  base: { numero: 7, publicadaEn: '2026-12-14T16:00:00Z' },
  secciones: [{ seccion: 'cat', resumen: { altas: 1, cambios: 2, bajas: 3 } }],
  faltantes: [{ campo: 'ambito', mensaje: 'Falta algo.' }],
  cat: {
    conceptosNuevos: [
      { id: 'k-1', codigo: 'C1', nombre: 'Nuevo', estado: 'activo', costoReferencia: 417.63 },
    ],
    conceptosDesactivados: [{ id: 'k-2', codigo: 'C2', nombre: 'Viejo', estado: 'inactivo' }],
    precios: [
      {
        conceptoId: 'k-1',
        concepto: { codigo: 'C1', nombre: 'Nuevo' },
        listaPrecioId: 'l-1',
        anterior: 100,
        nuevo: 112.5,
        variacionPct: 12.5,
        vigenteDesde: '2026-12-15T00:00:00Z',
      },
    ],
    politicas: [
      {
        listaPrecioId: 'l-1',
        categoriaId: null,
        antes: null,
        despues: { min: -5, max: 10, activa: true },
        vigenteDesde: '2026-12-15T00:00:00Z',
      },
    ],
    proporcionDePreciosQueCambian: 0.25,
    pagina: {
      pagina: 1,
      tamano: 25,
      totalConceptosNuevos: 1,
      totalConceptosDesactivados: 1,
      totalPrecios: 1,
    },
  },
} satisfies DiferenciasDelBorrador;

const CONTRATO_SUCURSALES = {
  ambito: 'empresa',
  numero: 7,
  elementos: [
    {
      sucursalId: 's-1',
      nombre: 'Norte Ficticia',
      estado: 'rechazada',
      motivo: 'Sin espacio',
      actualizadoEn: '2026-12-14T17:00:00Z',
    },
    { sucursalId: 's-2', nombre: 'Sur', estado: null, motivo: null, actualizadoEn: null },
  ],
} satisfies SucursalesDeVersion;

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return { s: TestBed.inject(VersionesServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Portal: servicio de versiones (IT-706; IT-688)', () => {
  it('mutación 5: un filtro vacío no se envía; siempre pagina y tamano; GET sin Idempotency-Key', async () => {
    const { s, ctl } = montar();
    const r = s.listar({ empresaId: '', ambito: undefined, pagina: 1, tamano: 25 });
    const c = ctl.expectOne((p) => p.url === P);
    expect(c.request.method).toBe('GET');
    expect(c.request.params.keys().sort()).toEqual(['pagina', 'tamano']);
    expect(c.request.headers.has('Idempotency-Key')).toBe(false);
    c.flush(CONTRATO_PAGINA);
    expect(await r).toEqual({ ok: true, valor: CONTRATO_PAGINA });
  });

  it('con filtros manda empresaId, ambito, pagina y tamano exactos', () => {
    const { s, ctl } = montar();
    void s.listar({ empresaId: 'e-1', ambito: 'automotriz', pagina: 3, tamano: 10 });
    const c = ctl.expectOne((p) => p.url === P);
    expect(c.request.params.get('empresaId')).toBe('e-1');
    expect(c.request.params.get('ambito')).toBe('automotriz');
    expect(c.request.params.get('pagina')).toBe('3');
    expect(c.request.params.get('tamano')).toBe('10');
  });

  it('las diferencias van a /versiones/borrador/diferencias y no mandan vacíos', async () => {
    const { s, ctl } = montar();
    const r = s.diferencias({ empresaId: '', ambito: 'empresa', pagina: 1, tamano: 25 });
    const c = ctl.expectOne((p) => p.url === `${P}/borrador/diferencias`);
    expect(c.request.method).toBe('GET');
    expect(c.request.params.keys().sort()).toEqual(['ambito', 'pagina', 'tamano']);
    c.flush(CONTRATO_DIFERENCIAS);
    expect(await r).toEqual({ ok: true, valor: CONTRATO_DIFERENCIAS });
  });

  it('las sucursales de una versión van a /versiones/{numero}/sucursales con sus filtros', async () => {
    const { s, ctl } = montar();
    const r = s.sucursales(7, { empresaId: 'e-1', ambito: '' });
    const c = ctl.expectOne((p) => p.url === `${P}/7/sucursales`);
    expect(c.request.method).toBe('GET');
    expect(c.request.params.keys()).toEqual(['empresaId']);
    c.flush(CONTRATO_SUCURSALES);
    expect(await r).toEqual({ ok: true, valor: CONTRATO_SUCURSALES });
  });

  it('prueba de contrato: el cuerpo de ejemplo trae exactamente los campos del contrato', () => {
    expect(Object.keys(CONTRATO_PAGINA.datos[0]!).sort()).toEqual(
      ['nota', 'numero', 'publicadaEn', 'publicadaPor', 'restauradaDe', 'tamano'].sort(),
    );
    expect(Object.keys(CONTRATO_DIFERENCIAS).sort()).toEqual(
      ['ambito', 'base', 'cat', 'empresaId', 'faltantes', 'huellaDelBorrador', 'secciones'].sort(),
    );
    expect(Object.keys(CONTRATO_DIFERENCIAS.cat.precios[0]!).sort()).toEqual(
      [
        'anterior',
        'concepto',
        'conceptoId',
        'listaPrecioId',
        'nuevo',
        'variacionPct',
        'vigenteDesde',
      ].sort(),
    );
    expect(Object.keys(CONTRATO_DIFERENCIAS.cat.politicas[0]!).sort()).toEqual(
      ['antes', 'categoriaId', 'despues', 'listaPrecioId', 'vigenteDesde'].sort(),
    );
    expect(Object.keys(CONTRATO_SUCURSALES.elementos[0]!).sort()).toEqual(
      ['actualizadoEn', 'estado', 'motivo', 'nombre', 'sucursalId'].sort(),
    );
  });

  it('cada error: 403, 404, 422 con su texto, 500 y sin red; nunca ok', async () => {
    const { s, ctl } = montar();
    const casos: [number, string | null, string, (m: string) => boolean][] = [
      [403, 'core.permiso.denegado', 'x', (m) => m.includes('permiso')],
      [404, 'core.no_existe', 'x', (m) => m.includes('alcance')],
      [
        422,
        'syn.datos_invalidos',
        'Obligatorio: empresaId.',
        (m) => m === 'Obligatorio: empresaId.',
      ],
      [500, null, '', (m) => m.length > 0],
    ];
    for (const [estado, codigo, mensaje, vale] of casos) {
      const r = s.sucursales(1, {});
      ctl
        .expectOne((p) => p.url === `${P}/1/sucursales`)
        .flush({ codigo, mensaje }, { status: estado, statusText: 'x' });
      const v = await r;
      expect(v.ok).toBe(false);
      if (!v.ok) {
        expect(v.error.estado).toBe(estado);
        expect(vale(v.error.mensaje)).toBe(true);
      }
    }
    const r = s.listar({ pagina: 1, tamano: 25 });
    ctl.expectOne((p) => p.url === P).error(new ProgressEvent('error'));
    const v = await r;
    expect(v.ok).toBe(false);
    if (!v.ok) expect(v.error.estado).toBe(0);
  });
});
