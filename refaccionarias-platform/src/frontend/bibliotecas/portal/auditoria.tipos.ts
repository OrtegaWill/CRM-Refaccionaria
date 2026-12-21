/**
 * Auditoría del portal, solo lectura (SPEC-SYN-003 §6 y §8.6; contrato de IT-740: `GET /portal/auditoria`). Los nombres se
 * copian de la ficha, no se suponen. El servidor aplica alcance, permiso y campos reservados (DEC-220).
 */
export interface UsuarioDeAuditoria {
  readonly id: string;
  readonly nombre: string | null;
}

export interface EntradaDeAuditoria {
  readonly id: string;
  readonly creadoEn: string;
  readonly usuario: UsuarioDeAuditoria | null;
  readonly dispositivoId: string | null;
  readonly sucursalId: string | null;
  readonly entidad: string;
  readonly entidadId: string | null;
  readonly accion: string;
  /** Texto, objeto o nulo; un campo reservado sin permiso llega como `"[oculto]"`. */
  readonly valoresAnteriores: unknown;
  readonly valoresNuevos: unknown;
  readonly autorizacionId: string | null;
  readonly correlacion: string | null;
}

export interface PaginaDeAuditoria {
  readonly datos: readonly EntradaDeAuditoria[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

/** Un filtro vacío no se envía. `desde` y `hasta` son instantes ISO (obligatorios). */
export interface FiltroDeAuditoria {
  readonly desde: string;
  readonly hasta: string;
  readonly empresaId?: string;
  readonly sucursalId?: string;
  readonly usuarioId?: string;
  readonly entidad?: string;
  readonly entidadId?: string;
  readonly accion?: string;
  readonly pagina: number;
  readonly tamano: number;
}

/** Textos de la pantalla, copiados a propósito (L4); `portal.mensajes.ts` no se toca en esta ficha. */
export const VALOR_OCULTO = '[oculto]';
export const TEXTO_VALOR_OCULTO = 'Oculto (sin permiso)';
export const CODIGO_AUDITORIA_SIN_PERMISO = 'core.permiso.denegado';
export const CODIGO_AUDITORIA_NO_EXISTE = 'core.no_existe';
export const MENSAJE_AUDITORIA_SIN_PERMISO = 'No tiene permiso para consultar la auditoría';
export const MENSAJE_AUDITORIA_NO_EXISTE = 'La empresa o sucursal no existe';
export const MENSAJE_AUDITORIA_RANGO = 'El rango no puede pasar de 31 días.';
export const MENSAJE_AUDITORIA_HASTA = 'La fecha final no puede ser anterior a la inicial.';
export const MENSAJE_AUDITORIA_FECHA = 'Elija una fecha.';
export const MENSAJE_AUDITORIA_USUARIO = 'El identificador del usuario no es válido.';
export const DIAS_MAXIMOS_DE_AUDITORIA = 31;
export const TAMANO_DE_AUDITORIA = 50;
