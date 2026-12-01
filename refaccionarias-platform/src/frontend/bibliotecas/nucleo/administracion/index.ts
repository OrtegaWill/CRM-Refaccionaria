/**
 * Administración de CORE (IT-016). Se importa de `@nucleo/administracion` y solo desde código de carga
 * diferida: desde `@nucleo` arrastraría estas llamadas al paquete inicial.
 */
export { AdministracionServicio } from './administracion.servicio';
export type { ConsultaDeLista, ConsultaDeUsuarios, Resultado } from './administracion.servicio';
export {
  CODIGO_CONTRASENA_NO_CUMPLE_POLITICA,
  CODIGO_CREDENCIALES_NO_VALIDAS,
  CODIGO_VERSION_OBSOLETA,
  MENSAJE_NO_EXISTE,
  MENSAJE_VERSION_OBSOLETA,
  errorUi,
  motivosDePolitica,
} from './administracion.errores';
export type { ClaseDeError, ErrorUi } from './administracion.errores';
export type * from './administracion.tipos';
