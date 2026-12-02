/**
 * Control de CORE (IT-020; SPEC-CORE-002 §5.1): bitácora, parámetros, catálogos, series, módulos,
 * respaldo, autorizaciones y archivos. Se importa de `@nucleo/control` y solo desde código de carga
 * diferida: el interceptor del 428 y la idempotencia, que sí van en el paquete inicial, se importan por ruta directa.
 */
export { ControlServicio } from './control.servicio';
export type * from './control.tipos';
export { AutorizacionesServicio } from '../autorizacion/autorizaciones.servicio';
export type { ConsultaDeAutorizaciones } from '../autorizacion/autorizaciones.servicio';
export type * from '../autorizacion/autorizacion.tipos';
export {
  ArchivosServicio,
  MENSAJE_ARCHIVO_GRANDE,
  MENSAJE_ARCHIVO_VACIO,
  MENSAJE_SOLO_IMAGENES,
  MENSAJE_TIPO_NO_PERMITIDO,
  TAMANO_MAXIMO_DE_ARCHIVO,
  TIPOS_DE_ARCHIVO_PERMITIDOS,
  TIPOS_DE_IMAGEN_PERMITIDOS,
  motivoDeRechazoDeArchivo,
} from '../archivos/archivos.servicio';
export {
  CABECERA_IDEMPOTENCIA,
  CODIGO_CUERPO_DISTINTO,
  IdempotenciaServicio,
  IntentoLogico,
  claveNueva,
} from '../idempotencia/idempotencia';
