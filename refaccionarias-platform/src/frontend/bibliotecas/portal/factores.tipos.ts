/**
 * Factores del usuario del portal (contrato fijo de IT-805, SPEC-SYN-003 §6): `/yo/factores`. Los nombres se copian de la
 * ficha. La lista nunca trae el secreto: solo `POST` lo devuelve, una vez.
 */
export interface Factor {
  readonly id: string;
  readonly tipo: string;
  readonly nombre: string;
  readonly confirmadoEn: string | null;
  readonly ultimoUsoEn: string | null;
  readonly creadoEn: string;
}

/** `POST /yo/factores` (201): el secreto base32 y el enlace `otpauth://` se muestran una sola vez y no se guardan. */
export interface FactorNuevo {
  readonly id: string;
  readonly secreto: string;
  readonly enlace: string;
}
