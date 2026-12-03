/** Fechas de captura de CRM: `AAAA-MM-DD`, la que escribe la persona. No calcula vencimientos: eso lo da el servidor. */

/** ¿Es una fecha real escrita como `AAAA-MM-DD`? */
export function esFechaReal(texto: string): boolean {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(texto.trim());
  if (!m) return false;
  const [a, mes, d] = [Number(m[1]), Number(m[2]), Number(m[3])];
  const f = new Date(Date.UTC(a, mes - 1, d));
  return f.getUTCFullYear() === a && f.getUTCMonth() === mes - 1 && f.getUTCDate() === d;
}

/** Días entre dos fechas `AAAA-MM-DD` (hasta menos desde). */
export function diasEntre(desde: string, hasta: string): number {
  const t = (s: string) => {
    const [a, m, d] = s.split('-').map(Number);
    return Date.UTC(a, m - 1, d);
  };
  return Math.round((t(hasta) - t(desde)) / 86_400_000);
}

const dos = (n: number) => String(n).padStart(2, '0');

/** Primer y último día del mes de `hoy` (hora de la PC), como `AAAA-MM-DD`. */
export function mesEnCurso(hoy: Date): { desde: string; hasta: string } {
  const a = hoy.getFullYear();
  const m = hoy.getMonth();
  const ultimo = new Date(a, m + 1, 0).getDate();
  return { desde: `${a}-${dos(m + 1)}-01`, hasta: `${a}-${dos(m + 1)}-${dos(ultimo)}` };
}

/** Primer y último día del mes de una fecha `AAAA-MM-DD` (la «hoy» de la sucursal que da el servidor). */
export function mesDeFecha(fecha: string): { desde: string; hasta: string } | null {
  if (!esFechaReal(fecha)) return null;
  const [a, m] = fecha.trim().split('-').map(Number);
  const ultimo = new Date(Date.UTC(a, m, 0)).getUTCDate();
  return { desde: `${a}-${dos(m)}-01`, hasta: `${a}-${dos(m)}-${dos(ultimo)}` };
}
