import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { TallerServicio } from './taller.servicio';
import {
  LADO_MAXIMO_DE_FOTO,
  dimensionesReducidas,
  prepararFoto,
  quitarMetadatosJpeg,
} from './imagen';

const BASE = '/api/v1/tal';
function preparar() {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
    ],
  });
  return { api: TestBed.inject(TallerServicio), ctl: TestBed.inject(HttpTestingController) };
}

describe('Servicio de TAL (IT-389; SPEC-TAL-001 §6.1, punto 4)', () => {
  it('abrir: POST /tal/ordenes con Idempotency-Key y el cuerpo tal cual', async () => {
    const { api, ctl } = preparar();
    const cuerpo = {
      ordenId: 'o',
      clienteId: 'c',
      unidadId: 'u',
      motivoIngreso: 'm',
      recepcion: { respuestas: [], pertenencias: [] },
    };
    const p = api.abrirOrden(cuerpo, 'clave-1');
    const r = ctl.expectOne(`${BASE}/ordenes`);
    expect(r.request.method).toBe('POST');
    expect(r.request.headers.get('Idempotency-Key')).toBe('clave-1');
    expect(r.request.body).toEqual(cuerpo);
    r.flush({ id: 'o', folio: 'S-1', estado: 'recibida', version: 1 });
    expect((await p).ok).toBe(true);
  });

  it('los errores del módulo salen con su texto en español y los datos extra en `cuerpo`', async () => {
    const { api, ctl } = preparar();
    const p = api.abrirOrden({} as never, 'k');
    ctl
      .expectOne(`${BASE}/ordenes`)
      .flush(
        { codigo: 'tal.unidad.con_orden_abierta', ordenes: [{ id: 'x' }] },
        { status: 409, statusText: 'x' },
      );
    const r = await p;
    expect(r.ok).toBe(false);
    if (!r.ok) {
      expect(r.error.mensaje).toBe('La unidad ya tiene una orden abierta.');
      expect(r.error.cuerpo?.['ordenes']).toEqual([{ id: 'x' }]);
    }
  });

  it('módulo deshabilitado (403): mensaje propio', async () => {
    const { api, ctl } = preparar();
    const p = api.obtenerOrden('o-1');
    ctl
      .expectOne(`${BASE}/ordenes/o-1`)
      .flush({ codigo: 'core.modulo.deshabilitado' }, { status: 403, statusText: 'x' });
    const r = await p;
    if (!r.ok) expect(r.error.mensaje).toBe('El taller no está habilitado.');
  });

  it('rutas de bitácora, recepción, aceptación, borradores, listas y campos', async () => {
    const { api, ctl } = preparar();
    void api.bitacora('o', 2, 25);
    expect(ctl.expectOne(`${BASE}/ordenes/o/bitacora?pagina=2&tamano=25`).request.method).toBe(
      'GET',
    );
    void api.aceptar('o', { sinAceptacionMotivo: 'x', version: 1 }, 'k');
    expect(ctl.expectOne(`${BASE}/ordenes/o/recepcion/aceptacion`).request.method).toBe('POST');
    void api.guardarBorrador('b', { titulo: 't', contenido: {} }, 'k');
    expect(ctl.expectOne(`${BASE}/recepciones-borrador/b`).request.method).toBe('PUT');
    void api.borrarBorrador('b', 'k');
    expect(ctl.expectOne(`${BASE}/recepciones-borrador/b`).request.method).toBe('DELETE');
    void api.guardarCampos('t', { campos: [] }, 'k');
    expect(ctl.expectOne(`${BASE}/campos-recepcion/t`).request.method).toBe('PUT');
    void api.editarLista('l', { nombre: 'n', momento: 'calidad', activa: true, puntos: [] }, 'k');
    expect(ctl.expectOne(`${BASE}/listas-verificacion/l`).request.method).toBe('PUT');
  });
});

describe('Fotografías de ingreso (IT-389; SPEC-TAL-001 §6.1, punto 6)', () => {
  it('reduce a 1600 px por lado conservando la proporción y no agranda', () => {
    expect(dimensionesReducidas(4000, 3000)).toEqual({ ancho: 1600, alto: 1200 });
    expect(dimensionesReducidas(3000, 4000)).toEqual({ ancho: 1200, alto: 1600 });
    expect(dimensionesReducidas(800, 600)).toEqual({ ancho: 800, alto: 600 });
    expect(LADO_MAXIMO_DE_FOTO).toBe(1600);
  });

  // JPEG mínimo: SOI, APP1 «Exif» con un renglón de ubicación, APP0 JFIF, SOS y EOI.
  const app1 = (texto: string) => {
    const t = [...new TextEncoder().encode(texto)];
    const largo = t.length + 2;
    return [0xff, 0xe1, largo >> 8, largo & 0xff, ...t];
  };
  const JPEG_CON_UBICACION = new Uint8Array([
    0xff,
    0xd8,
    ...app1('Exif\u0000\u0000GPSLatitude=19.43'),
    0xff,
    0xe0,
    0x00,
    0x04,
    0x4a,
    0x46,
    0xff,
    0xda,
    0x00,
    0x02,
    0x11,
    0x22,
    0xff,
    0xd9,
  ]);

  it('quita los segmentos con la ubicación (EXIF/XMP) y conserva la imagen', () => {
    const texto = (b: Uint8Array) => new TextDecoder('latin1').decode(b);
    expect(texto(JPEG_CON_UBICACION)).toContain('GPSLatitude');
    const limpio = quitarMetadatosJpeg(JPEG_CON_UBICACION);
    expect(texto(limpio)).not.toContain('GPS');
    expect(texto(limpio)).not.toContain('Exif');
    expect(Array.from(limpio.slice(-4))).toEqual([0x11, 0x22, 0xff, 0xd9]);
    expect(Array.from(limpio.slice(0, 2))).toEqual([0xff, 0xd8]);
  });

  it('prepararFoto devuelve un JPEG de 1600 px o menos y sin ubicación', async () => {
    let pedido = { ancho: 0, alto: 0 };
    const codificador = {
      decodificar: async () => ({ ancho: 4032, alto: 3024 }),
      aJpeg: async (_: Blob, ancho: number, alto: number) => {
        pedido = { ancho, alto };
        return new Blob([JPEG_CON_UBICACION as BlobPart], { type: 'image/jpeg' });
      },
    };
    const f = await prepararFoto(
      new File([new Uint8Array(10)], 'IMG_1.heic', { type: 'image/png' }),
      codificador,
    );
    expect(f.type).toBe('image/jpeg');
    expect(f.name).toBe('IMG_1.jpg');
    expect(Math.max(pedido.ancho, pedido.alto)).toBeLessThanOrEqual(1600);
    const bytes = new Uint8Array(await f.arrayBuffer());
    expect(new TextDecoder('latin1').decode(bytes)).not.toContain('GPS');
  });
});
