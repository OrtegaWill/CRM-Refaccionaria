/**
 * Administración de PCs de SYN (IT-017). Se importa de `@nucleo/dispositivo` y solo desde código de carga
 * diferida: desde `@nucleo` llevaría al paquete inicial lo que no necesita el inicio de sesión.
 */
export {
  CentralServicio,
  DispositivosServicio,
  MENSAJE_NOMBRE_REPETIDO,
  MENSAJE_PC_PROPIA,
  MENSAJE_TIPO_NO_VALIDO,
  MENSAJE_TRANSICION_DE_PC,
  errorDeDispositivos,
} from './dispositivos.servicio';
export type { ConsultaDeDispositivos } from './dispositivos.servicio';
export { DispositivosEdicionServicio } from './dispositivos-edicion.servicio';
export {
  ETIQUETA_ESTADO_DISPOSITIVO,
  ETIQUETA_METODO,
  ETIQUETA_PROTECCION,
  ETIQUETA_TIPO_DISPOSITIVO,
  TIPOS_DE_DISPOSITIVO,
  esTelefonoOTableta,
  etiquetaDeProteccion,
} from './dispositivos.tipos';
export type {
  AccionDeDispositivo,
  CambiosDeDispositivo,
  CodigoDeEnrolamiento,
  DatosDeDispositivoNuevo,
  Dispositivo,
  EstadoDeSincronizacion,
  EstadoDispositivo,
  MetodoDeDispositivo,
  ProteccionDeDispositivo,
} from './dispositivos.tipos';
