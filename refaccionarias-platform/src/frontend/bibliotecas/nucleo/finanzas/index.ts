/**
 * FIN (IT-038; SPEC-FIN-001 §5.1). Se importa de `@nucleo/finanzas` y solo desde código de carga diferida: nada de esto va
 * en el paquete inicial.
 */
export { CODIGO_SIN_LINEA, FinanzasServicio } from './finanzas.servicio';
export type { MotivoDeFinanzas } from './finanzas.servicio';
export { MENSAJES_FIN } from './finanzas.mensajes';
export type * from './finanzas.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
