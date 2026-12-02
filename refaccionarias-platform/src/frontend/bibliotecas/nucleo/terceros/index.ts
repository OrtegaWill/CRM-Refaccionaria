/**
 * TER (IT-024; SPEC-TER-001 §5.1). Se importa de `@nucleo/terceros` y solo desde código de carga
 * diferida: nada de esto va en el paquete inicial.
 */
export { TercerosServicio } from './terceros.servicio';
export { MENSAJES_TER } from './terceros.mensajes';
export type * from './terceros.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
