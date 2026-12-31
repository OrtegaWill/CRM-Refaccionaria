import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PublicacionServicio } from './publicacion.servicio';
import type { PeticionDePublicar, PeticionDeRestaurar } from './publicacion.tipos';
import type { VersionDelPortal } from './versiones.tipos';

/** Literales propios (L4), no las constantes del código: si el servidor o el código cambian un nombre, esto falla. */
const P = '/api/v1/portal';

const CONTRATO_PUBLICAR = {
  ambito: 'empresa',
  nota: 'Lista de diciembre',
  huellaDelBorrador: 'a1b2c3',
} satisfies PeticionDePublicar;

const CONTRATO_RESTAURAR = { nota: 'Volver a la 6' } satisfies PeticionDeRestaurar;

const CONTRATO_VERSION = {
  numero: 8,
  nota: 'Lista de diciembre',
  tamano: 4096,
  restauradaDe: null,
  publicadaEn: '2026-12-15T17:00:00Z',
  publicadaPor: 'u-9',
} satisfies VersionDelPortal;

function montar() {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  return { s: TestBed.inject(PublicacionServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Portal: servicio de publicar y restaurar versiones (IT-707; SPEC-SYN-003 §6)', () => {
  it('contrato: publicar manda exactamente ambito, nota y huellaDelBorrador, empresaId en la consulta y sin Idempotency-Key', () => {
    const { s, ctl } = montar();
    void s.publicar('e-7', { ...CONTRATO_PUBLICAR, extra: 'no' } as PeticionDePublicar);
    const req = ctl.expectOne((r) => r.url === `${P}/versiones`);
    expect(req.request.method).toBe('POST');
    expect(Object.keys(req.request.body as object).sort()).toEqual([
      'ambito',
      'huellaDelBorrador',
      'nota',
    ]);
    expect(req.request.body).toEqual({
      ambito: 'empresa',
      nota: 'Lista de diciembre',
      huellaDelBorrador: 'a1b2c3',
    });
    expect(req.request.params.keys()).toEqual(['empresaId']);
    expect(req.request.params.get('empresaId')).toBe('e-7');
    expect(req.request.headers.has('Idempotency-Key')).toBe(false);
    ctl.verify();
  });

  it('contrato: restaurar va a su ruta con empresaId y ambito en la consulta y solo la nota', () => {
    const { s, ctl } = montar();
    void s.restaurar(6, 'e-7', 'automotriz', CONTRATO_RESTAURAR);
    const req = ctl.expectOne((r) => r.url === `${P}/versiones/6/restaurar`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ nota: 'Volver a la 6' });
    expect(req.request.params.get('empresaId')).toBe('e-7');
    expect(req.request.params.get('ambito')).toBe('automotriz');
    expect(req.request.headers.has('Idempotency-Key')).toBe(false);
  });

  it('mutación 4: 201 es una versión nueva y 200 es «ya estaba publicada»', async () => {
    const { s, ctl } = montar();
    const nueva = s.publicar('e-7', CONTRATO_PUBLICAR);
    ctl
      .expectOne((r) => r.url === `${P}/versiones`)
      .flush(CONTRATO_VERSION, { status: 201, statusText: 'Created' });
    expect(await nueva).toEqual({ ok: true, valor: { version: CONTRATO_VERSION, creada: true } });

    const repetida = s.publicar('e-7', CONTRATO_PUBLICAR);
    ctl
      .expectOne((r) => r.url === `${P}/versiones`)
      .flush(CONTRATO_VERSION, { status: 200, statusText: 'OK' });
    expect(await repetida).toEqual({
      ok: true,
      valor: { version: CONTRATO_VERSION, creada: false },
    });
  });

  const errores: [number, string, string][] = [
    [409, 'syn.version.borrador_cambio', 'El borrador cambió mientras usted lo revisaba'],
    [422, 'syn.version.sin_clave_de_firma', 'clave para firmar'],
    [403, 'core.permiso.denegado', 'No tiene permiso para publicar'],
    [404, 'core.no_existe', 'Ya no existe'],
    [403, 'portal.sesion.confirmar', 'repetir su segundo factor'],
  ];
  for (const [estado, codigo, texto] of errores) {
    it(`error ${estado} ${codigo}: nunca es ok y conserva el código`, async () => {
      const { s, ctl } = montar();
      const r = s.publicar('e-7', CONTRATO_PUBLICAR);
      ctl
        .expectOne((x) => x.url === `${P}/versiones`)
        .flush(
          { codigo, mensaje: 'Texto ficticio del servidor.' },
          { status: estado, statusText: 'x' },
        );
      const v = await r;
      expect(v.ok).toBe(false);
      if (v.ok) return;
      expect(v.error.estado).toBe(estado);
      expect(v.error.codigo).toBe(codigo);
      expect(v.error.mensaje).toContain(texto);
      ctl.verify();
    });
  }

  it('422 no_publicable y datos_invalidos traen el detalle por campo', async () => {
    const { s, ctl } = montar();
    const r = s.publicar('e-7', CONTRATO_PUBLICAR);
    ctl
      .expectOne((x) => x.url === `${P}/versiones`)
      .flush(
        {
          codigo: 'syn.version.no_publicable',
          mensaje: 'x',
          detalle: [{ campo: 'cat.precio', mensaje: 'Falta la lista base.' }],
        },
        { status: 422, statusText: 'x' },
      );
    expect(await r).toEqual({
      ok: false,
      error: {
        estado: 422,
        codigo: 'syn.version.no_publicable',
        mensaje: 'Faltan datos para publicar.',
        detalle: [{ campo: 'cat.precio', mensaje: 'Falta la lista base.' }],
      },
    });

    const d = s.restaurar(6, 'e-7', 'empresa', CONTRATO_RESTAURAR);
    ctl
      .expectOne((x) => x.url === `${P}/versiones/6/restaurar`)
      .flush(
        {
          codigo: 'syn.datos_invalidos',
          mensaje: 'x',
          detalle: [{ campo: 'nota', mensaje: 'Obligatoria.' }],
        },
        { status: 422, statusText: 'x' },
      );
    const v = await d;
    expect(v.ok ? null : v.error.detalle).toEqual([{ campo: 'nota', mensaje: 'Obligatoria.' }]);
  });

  it('IT-738 AC1: el 422 de restaurar propaga campos.nota tal cual; no inventa campos', async () => {
    const { s, ctl } = await montar();
    const d = s.restaurar(6, 'e-7', 'empresa', CONTRATO_RESTAURAR);
    ctl
      .expectOne((x) => x.url === `${P}/versiones/6/restaurar`)
      .flush(
        { codigo: 'syn.datos_invalidos', mensaje: 'x', campos: { nota: 'Demasiado corta.' } },
        { status: 422, statusText: 'x' },
      );
    const v = await d;
    expect(v.ok ? null : v.error.campos).toEqual({ nota: 'Demasiado corta.' });
    expect(v.ok ? null : v.error.detalle).toBeUndefined();
  });

  it('sin red: estado 0, sin reintento propio', async () => {
    const { s, ctl } = montar();
    const r = s.publicar('e-7', CONTRATO_PUBLICAR);
    ctl
      .expectOne((x) => x.url === `${P}/versiones`)
      .error(new ProgressEvent('error'), { status: 0 });
    const v = await r;
    expect(v.ok ? null : v.error.estado).toBe(0);
    ctl.verify();
  });
});
