import { tienePermiso } from '@nucleo/sesion/permisos';
import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';

/** Los dos permisos de CRM (SPEC-CRM-001 §6.1, punto 6). Ocultar es comodidad; el servidor decide. */
export const PERMISOS_CRM = {
  registrar: 'crm.actividad.registrar',
  consultarTodas: 'crm.actividad.consultar_todas',
  /** Crear y trabajar prospectos y oportunidades (SPEC-CRM-002 §9). */
  administrarOportunidades: 'crm.oportunidad.administrar',
} as const;

/** Con cualquiera de los dos se lee (las rutas de «sesión»). Sin ninguno no hay menú, panel ni pestaña. */
export const puedeLeerCrm = (permisos: readonly PermisoConcedido[]): boolean =>
  tienePermiso(permisos, PERMISOS_CRM.registrar) ||
  tienePermiso(permisos, PERMISOS_CRM.consultarTodas);

/** Prospectos y oportunidades se leen con cualquiera de los tres (el servidor filtra lo que se ve: lo ajeno es 404). */
export const puedeLeerEmbudo = (permisos: readonly PermisoConcedido[]): boolean =>
  puedeLeerCrm(permisos) || tienePermiso(permisos, PERMISOS_CRM.administrarOportunidades);
