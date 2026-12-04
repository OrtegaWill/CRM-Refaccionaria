/** Aviso mayor de vigencia: el valor por omisión de `fis.certificado_alerta_dias` (SPEC-FIS-001 §6.1 punto 5). */
export const DIAS_DE_ALERTA = 60;

/** Avisos de vencimiento (SPEC-FIS-001 §6.1 punto 14): al parámetro y además a 30, 15 y 7 días. */
export const AVISOS_DE_VIGENCIA: readonly number[] = [DIAS_DE_ALERTA, 30, 15, 7];

export type EstadoDeVigencia = 'vencido' | 'por-vencer' | 'vigente';

export interface Vigencia {
  readonly estado: EstadoDeVigencia;
  readonly dias: number;
  /** El aviso más cercano que ya se alcanzó; solo cuando está por vencer. */
  readonly aviso?: number;
}

export function estadoDeVigencia(hasta: string, ahora = Date.now()): Vigencia {
  const resto = new Date(hasta).getTime() - ahora;
  const dias = Math.floor(resto / 86_400_000);
  if (resto <= 0) return { estado: 'vencido', dias };
  const alcanzados = AVISOS_DE_VIGENCIA.filter((u) => dias <= u);
  return alcanzados.length
    ? { estado: 'por-vencer', dias, aviso: Math.min(...alcanzados) }
    : { estado: 'vigente', dias };
}

/** A una semana o vencido ya no es solo una advertencia. */
export const tonoDeVigencia = (v: Vigencia): 'peligro' | 'advertencia' =>
  v.estado === 'vencido' || (v.aviso !== undefined && v.aviso <= 7) ? 'peligro' : 'advertencia';
