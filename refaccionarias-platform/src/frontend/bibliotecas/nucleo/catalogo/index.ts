/**
 * CAT (IT-024; SPEC-CAT-001 §5.1). Se importa de `@nucleo/catalogo` y solo desde código de carga
 * diferida: nada de esto va en el paquete inicial.
 */
export { CatalogoServicio } from './catalogo.servicio';
export { MENSAJES_CAT } from './catalogo.mensajes';
export type * from './catalogo.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
