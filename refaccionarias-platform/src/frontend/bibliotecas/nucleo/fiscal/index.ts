/**
 * FIS (IT-068; SPEC-FIS-001 §6.1). Se importa de `@nucleo/fiscal` y solo desde código de carga diferida: nada de esto va
 * en el paquete inicial.
 */
export { FiscalServicio } from './fiscal.servicio';
export { MENSAJES_FIS, errorDeCampo } from './fiscal.mensajes';
export type * from './fiscal.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
