/**
 * COM (IT-038; SPEC-COM-001 §5.1). Se importa de `@nucleo/compras` y solo desde código de carga diferida: nada de esto va
 * en el paquete inicial.
 */
export { ComprasServicio } from './compras.servicio';
export type { MotivoDeCompras } from './compras.servicio';
export { MENSAJES_COM } from './compras.mensajes';
export type * from './compras.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
export {
  INTERVALO_DEL_LATIDO_MS,
  anotarOperacion,
  diarioDeComprasDisponible,
  operacionesDeOtraPestana,
  operacionesSinResolver,
  renovarLatidoDeOperacion,
  resolverOperacion,
  tomarOperacion,
} from './diario-de-compras';
export type { EntradaDeDiarioDeCompras, TipoDeOperacionDeCompras } from './diario-de-compras';
