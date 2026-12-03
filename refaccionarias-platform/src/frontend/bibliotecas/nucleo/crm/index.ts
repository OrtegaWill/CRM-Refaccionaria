/** CRM (IT-061; SPEC-CRM-001 §6.1). Se importa de `@nucleo/crm` y solo desde código de carga diferida. */
export { CrmServicio } from './crm.servicio';
export { PendientesCrmServicio } from './pendientes.servicio';
export {
  CODIGO_CRM_DESHABILITADO,
  MENSAJES_CRM,
  MENSAJE_CRM_DESHABILITADO,
} from './crm.mensajes';
export type * from './crm.tipos';
export type { ErrorDeApi, ResultadoApi } from '../comun/llamar-api';
