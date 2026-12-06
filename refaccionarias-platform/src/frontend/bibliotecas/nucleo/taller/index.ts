/** TAL (IT-389; SPEC-TAL-001 §6.1). Se importa de `@nucleo/taller` y solo desde código de carga diferida. */
export { TallerServicio } from './taller.servicio';
export {
  AVISO_SIN_CONEXION,
  CODIGO_TAL_DESHABILITADO,
  MENSAJES_TAL,
  MENSAJE_TAL_DESHABILITADO,
} from './taller.mensajes';
export {
  LADO_MAXIMO_DE_FOTO,
  dimensionesReducidas,
  prepararFoto,
  quitarMetadatosJpeg,
  codificadorDelNavegador,
  CODIFICADOR_DE_FOTOS,
} from './imagen';
export type { Codificador, MapaDeBits } from './imagen';
export type * from './taller.tipos';
export { ENTIDAD_FIRMA_INGRESO, ENTIDAD_FOTOS_INGRESO } from './taller.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
