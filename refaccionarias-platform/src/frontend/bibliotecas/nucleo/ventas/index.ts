/**
 * VEN (IT-033; SPEC-VEN-001 §6.1). Se importa de `@nucleo/ventas` y solo desde código de carga diferida: nada de esto va
 * en el paquete inicial.
 */
export { VentasServicio } from './ventas.servicio';
export {
  ENTERO_QUE_PARECE_CODIGO,
  MENSAJE_CANTIDAD_QUE_PARECE_CODIGO,
  MENSAJES_VEN,
} from './ventas.mensajes';
export { CotizacionesServicio } from './cotizaciones.servicio';
export { MENSAJES_COTIZACION } from './cotizaciones.mensajes';
export { EntradaDeTicket } from './entrada-de-ticket';
export type { LineaDeEntrada } from './entrada-de-ticket';
export { DevolucionesServicio } from './devoluciones.servicio';
export { MENSAJES_DEVOLUCION } from './devoluciones.mensajes';
export { AnticiposServicio } from './anticipos.servicio';
export { MENSAJES_ANTICIPO } from './anticipos.mensajes';
export type * from './anticipos.tipos';
export { BUSCADOR_DE_MOSTRADOR } from './buscador';
export type { BuscadorDeMostrador, RespuestaDeMostrador, ResultadoDeMostrador } from './buscador';
export type * from './ventas.tipos';
export type * from './cotizaciones.tipos';
export type * from './devoluciones.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
export {
  INTERVALO_DEL_LATIDO_MS,
  anotarOperacionDeDinero,
  diarioDeDineroDisponible,
  dineroDeOtraPestana,
  dineroSinResolver,
  renovarLatidoDeDinero,
  resolverOperacionDeDinero,
  tomarOperacionDeDinero,
} from './diario-de-dinero';
export type { EntradaDeDiarioDeDinero, TipoDeOperacionDeDinero } from './diario-de-dinero';
