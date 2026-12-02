/**
 * VEN (IT-033; SPEC-VEN-001 §6.1). Se importa de `@nucleo/ventas` y solo desde código de carga diferida: nada de esto va
 * en el paquete inicial.
 */
export { VentasServicio } from './ventas.servicio';
export { MENSAJES_VEN } from './ventas.mensajes';
export { BUSCADOR_DE_MOSTRADOR } from './buscador';
export type { BuscadorDeMostrador, RespuestaDeMostrador, ResultadoDeMostrador } from './buscador';
export type * from './ventas.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
