/**
 * Administración de PCs de SYN (IT-017). Se importa de `@nucleo/dispositivo` y solo desde código de carga
 * diferida: desde `@nucleo` llevaría al paquete inicial lo que no necesita el inicio de sesión.
 */
export { CentralServicio, DispositivosServicio, MENSAJE_PC_PROPIA } from './dispositivos.servicio';
export type { ConsultaDeDispositivos } from './dispositivos.servicio';
export {
  ETIQUETA_ESTADO_DISPOSITIVO,
  ETIQUETA_TIPO_DISPOSITIVO,
  TIPOS_DE_DISPOSITIVO,
} from './dispositivos.tipos';
export type {
  AccionDeDispositivo,
  CodigoDeEnrolamiento,
  DatosDeDispositivoNuevo,
  Dispositivo,
  EstadoDeSincronizacion,
  EstadoDispositivo,
} from './dispositivos.tipos';
