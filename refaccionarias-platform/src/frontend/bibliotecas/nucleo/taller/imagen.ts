import { InjectionToken } from '@angular/core';

/** Fotografías de ingreso (SPEC-TAL-001 §6.1, punto 6): 1600 px por lado como máximo, JPEG y sin ubicación. */
export const LADO_MAXIMO_DE_FOTO = 1600;

/** Dimensiones reducidas conservando la proporción; nunca se agranda. */
export function dimensionesReducidas(ancho: number, alto: number, maximo = LADO_MAXIMO_DE_FOTO) {
  const mayor = Math.max(ancho, alto);
  if (mayor <= maximo) return { ancho, alto };
  const f = maximo / mayor;
  return { ancho: Math.max(1, Math.round(ancho * f)), alto: Math.max(1, Math.round(alto * f)) };
}

/**
 * Quita de un JPEG los segmentos de metadatos (APP1 con EXIF y XMP, que llevan la ubicación, y APP13) sin
 * recodificar. Es la segunda defensa: recodificar con canvas ya los descarta.
 */
export function quitarMetadatosJpeg(bytes: Uint8Array): Uint8Array {
  if (bytes.length < 4 || bytes[0] !== 0xff || bytes[1] !== 0xd8) return bytes;
  const salida: number[] = [0xff, 0xd8];
  let i = 2;
  while (i + 4 <= bytes.length) {
    if (bytes[i] !== 0xff) break;
    const marca = bytes[i + 1];
    if (marca === 0xda) break; // inicio de los datos de la imagen
    const largo = (bytes[i + 2] << 8) | bytes[i + 3];
    const fin = i + 2 + largo;
    if (marca !== 0xe1 && marca !== 0xed)
      for (let k = i; k < fin && k < bytes.length; k++) salida.push(bytes[k]);
    i = fin;
  }
  const cola = bytes.subarray(Math.min(i, bytes.length));
  const r = new Uint8Array(salida.length + cola.length);
  r.set(salida, 0);
  r.set(cola, salida.length);
  return r;
}

export interface MapaDeBits {
  readonly ancho: number;
  readonly alto: number;
}
/** Lo que depende del navegador (decodificar y dibujar); se sustituye en las pruebas. */
export interface Codificador {
  decodificar(archivo: Blob): Promise<MapaDeBits>;
  aJpeg(origen: Blob, ancho: number, alto: number): Promise<Blob>;
}

/** Reduce y recodifica a JPEG, y limpia los metadatos que hubieran quedado. */
export async function prepararFoto(
  archivo: File,
  c: Codificador = codificadorDelNavegador,
): Promise<File> {
  const m = await c.decodificar(archivo);
  const d = dimensionesReducidas(m.ancho, m.alto);
  const jpeg = await c.aJpeg(archivo, d.ancho, d.alto);
  const limpio = quitarMetadatosJpeg(new Uint8Array(await jpeg.arrayBuffer()));
  const nombre = archivo.name.replace(/\.[^.]+$/, '') || 'foto';
  return new File([limpio as BlobPart], `${nombre}.jpg`, { type: 'image/jpeg' });
}

export const codificadorDelNavegador: Codificador = {
  decodificar: async (b) => {
    const m = await createImageBitmap(b);
    return { ancho: m.width, alto: m.height };
  },
  aJpeg: async (b, ancho, alto) => {
    const m = await createImageBitmap(b);
    const lienzo = document.createElement('canvas');
    lienzo.width = ancho;
    lienzo.height = alto;
    lienzo.getContext('2d')?.drawImage(m, 0, 0, ancho, alto);
    return new Promise<Blob>((ok, mal) =>
      lienzo.toBlob((x) => (x ? ok(x) : mal(new Error('sin imagen'))), 'image/jpeg', 0.85),
    );
  },
};

/** El codificador que usa la pantalla; las pruebas lo sustituyen (jsdom no decodifica imágenes). */
export const CODIFICADOR_DE_FOTOS = new InjectionToken<Codificador>('CODIFICADOR_DE_FOTOS', {
  providedIn: 'root',
  factory: () => codificadorDelNavegador,
});
