/**
 * INV (IT-030; SPEC-INV-001 §5.1 y SPEC-INV-002 §5.1). Se importa de `@nucleo/inventarios` y solo desde código de
 * carga diferida: nada de esto va en el paquete inicial.
 */
export { InventariosServicio } from './inventarios.servicio';
export { MENSAJES_INV } from './inventarios.mensajes';
export {
  INTERVALO_DEL_LATIDO_MS,
  diarioDeSolicitudes,
  guardarPorReutilizar,
  porReutilizar,
  soltarPorReutilizar,
} from './diario-de-solicitudes';
export type { EntradaDeSolicitud, TipoDeSolicitud } from './diario-de-solicitudes';
export { NIVELES_DE_UBICACION } from './inventarios.tipos';
export type * from './inventarios.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
