/** Atajos de periodo de la pantalla de reportes (SPEC-REP-001 §6.1 punto 6). Fechas `AAAA-MM-DD` de calendario, inclusivas. */

export type AtajoDePeriodo = 'hoy' | 'ayer' | 'semana' | 'mes' | 'mesAnterior';

export const ATAJOS: readonly { readonly valor: AtajoDePeriodo; readonly etiqueta: string }[] = [
  { valor: 'hoy', etiqueta: 'Hoy' },
  { valor: 'ayer', etiqueta: 'Ayer' },
  { valor: 'semana', etiqueta: 'Esta semana' },
  { valor: 'mes', etiqueta: 'Este mes' },
  { valor: 'mesAnterior', etiqueta: 'Mes anterior' },
];

const dos = (n: number) => String(n).padStart(2, '0');

/** `AAAA-MM-DD` de una fecha de calendario (día local; sin pasar por UTC). */
export const aIso = (f: Date): string =>
  `${f.getFullYear()}-${dos(f.getMonth() + 1)}-${dos(f.getDate())}`;

const aFecha = (iso: string): Date => {
  const [a, m, d] = iso.split('-').map(Number);
  return new Date(a, m - 1, d);
};

/**
 * El periodo de un atajo a partir de «hoy» (la fecha local). La semana empieza el lunes y llega hasta hoy; el mes, desde el
 * día 1 hasta hoy; el mes anterior, completo.
 */
export function periodoDe(atajo: AtajoDePeriodo, hoy: string): { desde: string; hasta: string } {
  const h = aFecha(hoy);
  switch (atajo) {
    case 'hoy':
      return { desde: hoy, hasta: hoy };
    case 'ayer': {
      const a = new Date(h.getFullYear(), h.getMonth(), h.getDate() - 1);
      return { desde: aIso(a), hasta: aIso(a) };
    }
    case 'semana': {
      const atras = (h.getDay() + 6) % 7;
      return {
        desde: aIso(new Date(h.getFullYear(), h.getMonth(), h.getDate() - atras)),
        hasta: hoy,
      };
    }
    case 'mes':
      return { desde: aIso(new Date(h.getFullYear(), h.getMonth(), 1)), hasta: hoy };
    case 'mesAnterior':
      return {
        desde: aIso(new Date(h.getFullYear(), h.getMonth() - 1, 1)),
        hasta: aIso(new Date(h.getFullYear(), h.getMonth(), 0)),
      };
  }
}

const MESES = [
  'enero',
  'febrero',
  'marzo',
  'abril',
  'mayo',
  'junio',
  'julio',
  'agosto',
  'septiembre',
  'octubre',
  'noviembre',
  'diciembre',
];

/** «3 de diciembre», o «1 al 7 de diciembre», o «28 de noviembre al 3 de diciembre de 2026» según el caso. */
export function periodoEnPalabras(desde: string, hasta: string): string {
  const d = aFecha(desde);
  const h = aFecha(hasta);
  if (desde === hasta) return `${h.getDate()} de ${MESES[h.getMonth()]}`;
  if (d.getFullYear() === h.getFullYear() && d.getMonth() === h.getMonth())
    return `${d.getDate()} al ${h.getDate()} de ${MESES[h.getMonth()]}`;
  const anio = d.getFullYear() === h.getFullYear() ? '' : ` de ${d.getFullYear()}`;
  return `${d.getDate()} de ${MESES[d.getMonth()]}${anio} al ${h.getDate()} de ${MESES[h.getMonth()]} de ${h.getFullYear()}`;
}
