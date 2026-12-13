/**
 * Hoy, `AAAA-MM-DD`, en una zona IANA: el día que el servidor considera hoy (IT-562). `null` si no hay zona o el equipo
 * no la conoce; no se sustituye por la del aparato.
 */
export function hoyEnZona(zona: string | null | undefined, ahora = new Date()): string | null {
  if (!zona) return null;
  try {
    const partes = new Intl.DateTimeFormat('en-US', {
      timeZone: zona,
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
    }).formatToParts(ahora);
    const de = (tipo: Intl.DateTimeFormatPartTypes) => partes.find((p) => p.type === tipo)?.value;
    return `${de('year')}-${de('month')}-${de('day')}`;
  } catch {
    return null;
  }
}
