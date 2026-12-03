/** Aviso mayor de vigencia: el valor por omisión de `fis.certificado_alerta_dias` (SPEC-FIS-001 §6.1 punto 5). */
export const DIAS_DE_ALERTA = 60;

export type EstadoDeVigencia = 'vencido' | 'por-vencer' | 'vigente';

export function estadoDeVigencia(
  hasta: string,
  ahora = Date.now(),
): { estado: EstadoDeVigencia; dias: number } {
  const resto = new Date(hasta).getTime() - ahora;
  const dias = Math.floor(resto / 86_400_000);
  if (resto <= 0) return { estado: 'vencido', dias };
  return { estado: dias <= DIAS_DE_ALERTA ? 'por-vencer' : 'vigente', dias };
}
