/**
 * POS (IT-033; SPEC-POS-001 §5.1). Se importa de `@nucleo/pos` y solo desde código de carga diferida: nada de esto va en el
 * paquete inicial.
 */
export {
  CODIGO_SIN_TURNO,
  PosServicio,
  sinEsperadoSiAbierto,
  soloLoDeclarado,
} from './pos.servicio';
export { MENSAJES_POS } from './pos.mensajes';
export {
  anotarCobro,
  anticiposSinResolver,
  cobrosDeOtraPestana,
  cobrosPendientesDe,
  cobrosSinResolver,
  cobroDeOtraPestanaDe,
  cobroSinResolverDe,
  diarioDisponible,
  duenoDeEstaPestana,
  pestanaLista,
  pestanaViva,
  usarPestana,
  INTERVALO_DEL_LATIDO_MS,
  renovarLatido,
  resolverCobro,
  tomarCobro,
} from './diario-de-cobro';
export type { EntradaDeDiario, RutaDelCobro } from './diario-de-cobro';
export type * from './pos.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
export { crearPestana } from '../comun/pestana';
export type { AlmacenLike, CandadosLike, DependenciasDePestana, Pestana } from '../comun/pestana';
