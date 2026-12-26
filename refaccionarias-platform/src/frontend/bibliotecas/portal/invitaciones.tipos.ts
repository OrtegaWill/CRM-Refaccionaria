/**
 * Invitaciones del portal (contrato fijo de IT-804, SPEC-SYN-003 §6): `GET` y `DELETE /invitaciones`. Los nombres se copian de
 * la ficha. Nunca viaja el código ni su resumen.
 */
export type EstadoDeInvitacion = 'pendiente' | 'usada' | 'vencida';

export interface Invitacion {
  readonly id: string;
  readonly correo: string;
  readonly tipo: string;
  readonly estado: EstadoDeInvitacion;
  readonly venceEn: string;
  readonly invitadoPor: string | null;
  readonly usadaEn: string | null;
  readonly creadoEn: string;
}

export interface PaginaDeInvitaciones {
  readonly datos: readonly Invitacion[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

export interface FiltroDeInvitaciones {
  readonly estado?: EstadoDeInvitacion | '';
  readonly pagina: number;
  readonly tamano: number;
}
