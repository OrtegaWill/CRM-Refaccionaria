/**
 * Publicar y restaurar versiones desde el portal (enmienda de la política de precios F5b; IT-707; servidor
 * `Sincronizacion.Api/RutasDeVersionesDelPortal.cs` de IT-701). Los nombres y códigos se copian del servidor; los textos de
 * esta ficha viven aquí porque `portal.mensajes.ts` no se toca.
 */
import type { ErrorDelPortal } from './portal.tipos';
import type { VersionDelPortal } from './versiones.tipos';

/** `POST /versiones?empresaId`: exactamente estas tres claves. Sin `Idempotency-Key`: la repetición la resuelve la huella. */
export interface PeticionDePublicar {
  readonly ambito: string;
  readonly nota: string;
  readonly huellaDelBorrador: string;
}

/** `POST /versiones/{numero}/restaurar?empresaId&ambito`. */
export interface PeticionDeRestaurar {
  readonly nota: string;
}

/** 201 crea un número nuevo (`creada`); 200 es la repetición: ya estaba publicada con ese número. */
export interface ResultadoDePublicar {
  readonly version: VersionDelPortal;
  readonly creada: boolean;
}

/** Un renglón de `detalle` del 422 (`syn.version.no_publicable`, `syn.datos_invalidos`). */
export interface DetalleDePublicacion {
  readonly campo: string;
  readonly mensaje: string;
}

export interface ErrorDePublicacion extends ErrorDelPortal {
  readonly detalle?: readonly DetalleDePublicacion[];
}

export type ResultadoDePublicacion<T> =
  | { readonly ok: true; readonly valor: T }
  | { readonly ok: false; readonly error: ErrorDePublicacion };

export const CODIGO_BORRADOR_CAMBIO = 'syn.version.borrador_cambio';
export const CODIGO_NO_PUBLICABLE = 'syn.version.no_publicable';
export const CODIGO_SIN_CLAVE_DE_FIRMA = 'syn.version.sin_clave_de_firma';
export const CODIGO_SYN_DATOS_INVALIDOS = 'syn.datos_invalidos';

/** La nota la valida también el servidor: obligatoria y de 500 caracteres como máximo, ya recortada. */
export const LARGO_MAXIMO_DE_NOTA = 500;

export const MENSAJES_PUBLICACION: Readonly<Record<string, string>> = {
  [CODIGO_BORRADOR_CAMBIO]:
    'El borrador cambió mientras usted lo revisaba; vuelva a ver las diferencias.',
  [CODIGO_NO_PUBLICABLE]: 'Faltan datos para publicar.',
  [CODIGO_SIN_CLAVE_DE_FIRMA]:
    'El central no tiene clave para firmar versiones. Avise al administrador.',
  [CODIGO_SYN_DATOS_INVALIDOS]: 'Revise los datos.',
  'core.permiso.denegado': 'No tiene permiso para publicar versiones. Pídalo al administrador.',
  'core.no_existe': 'Ya no existe o no está a su alcance.',
};

export const MENSAJE_PUBLICAR_CANCELADO = 'No se publicó: no se repitió el segundo factor.';
export const MENSAJE_RESTAURAR_CANCELADO = 'No se restauró: no se repitió el segundo factor.';
export const MENSAJE_SIN_RESPUESTA =
  'No hubo respuesta: puede que sí haya quedado. Repita el mismo envío; si ya estaba, se le dirá.';
export const MENSAJE_NOTA_VACIA = 'Escriba una nota: es obligatoria.';
export const MENSAJE_NOTA_LARGA = `La nota tiene más de ${LARGO_MAXIMO_DE_NOTA} caracteres.`;
export const MENSAJE_SIN_HUELLA = 'Para publicar hace falta ver primero qué cambia en el borrador.';
export const MENSAJE_CON_FALTANTES = 'No se puede publicar mientras falten datos.';
export const EXPLICACION_RESTAURAR =
  'Restaurar publica de nuevo el contenido de esta versión con un número nuevo. No cambia el borrador: las diferencias siguientes mostrarán lo que se deshizo.';

export function textoDePublicada(r: ResultadoDePublicar): string {
  return r.creada
    ? `Versión ${r.version.numero} publicada.`
    : `Ya estaba publicada como versión ${r.version.numero}.`;
}

export function textoDeRestaurada(r: ResultadoDePublicar, origen: number): string {
  return r.creada
    ? `Versión ${origen} restaurada como versión ${r.version.numero}.`
    : `Ya estaba publicada como versión ${r.version.numero}.`;
}
