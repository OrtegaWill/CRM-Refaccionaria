/**
 * AUT (IT-032; SPEC-AUT-001 §5.1). Se importa de `@nucleo/automotriz` y solo desde código de carga diferida: nada de
 * esto va en el paquete inicial.
 */
export { AutomotrizServicio } from './automotriz.servicio';
export { MENSAJES_AUT, mensajeDeFila } from './automotriz.mensajes';
export type * from './automotriz.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
