import type { TipoDeColumna } from '@nucleo/reportes';

const NUM = (min: number, max: number) =>
  new Intl.NumberFormat('es-MX', { minimumFractionDigits: min, maximumFractionDigits: max });
const F_IMPORTE = NUM(2, 2);
const F_COSTO = NUM(4, 4);
const F_CANTIDAD = NUM(0, 4);
const F_ENTERO = NUM(0, 0);
const F_HORA = new Intl.DateTimeFormat('es-MX', { dateStyle: 'short', timeStyle: 'short' });

const SIN_DATO = '—';

function aNumero(v: unknown): number | null {
  if (typeof v === 'number') return Number.isFinite(v) ? v : null;
  if (typeof v === 'string' && v.trim() !== '' && Number.isFinite(Number(v))) return Number(v);
  return null;
}

/**
 * Cómo se escribe un valor que mandó el servidor. Solo da formato: **no suma ni redondea** (criterio 1). Un negativo lleva
 * signo (`-1,234.50`), no solo color. Un valor ausente de una cifra se muestra «—», nunca como cero.
 */
export function formatearValor(tipo: TipoDeColumna | string, v: unknown): string {
  if (v === null || v === undefined || v === '')
    return tipo === 'texto' || tipo === 'codigo' ? '' : cifraVacia(tipo);
  switch (tipo) {
    case 'importe':
      return con(F_IMPORTE, v);
    case 'costo':
      return con(F_COSTO, v);
    case 'cantidad':
      return con(F_CANTIDAD, v);
    case 'entero':
      return con(F_ENTERO, v);
    case 'porcentaje': {
      const t = con(F_IMPORTE, v);
      return t === SIN_DATO ? t : `${t} %`;
    }
    case 'logico':
      return v === true || v === 'true' ? 'Sí' : 'No';
    case 'persona':
      return typeof v === 'object' ? String((v as { nombre?: unknown }).nombre ?? '') : String(v);
    case 'fecha':
      return /^\d{4}-\d{2}-\d{2}/.test(String(v)) ? fechaCorta(String(v).slice(0, 10)) : String(v);
    case 'fechaHora': {
      const d = new Date(String(v));
      return Number.isNaN(d.getTime()) ? String(v) : F_HORA.format(d);
    }
    default:
      return String(v);
  }
}

function con(f: Intl.NumberFormat, v: unknown): string {
  const n = aNumero(v);
  return n === null ? SIN_DATO : f.format(n);
}

function cifraVacia(tipo: string): string {
  return ['importe', 'costo', 'cantidad', 'entero', 'porcentaje'].includes(tipo) ? SIN_DATO : '';
}

/** `2026-12-03` → `03/12/2026`, sin pasar por `Date` (no se corre un día por la zona). */
export function fechaCorta(iso: string): string {
  const [a, m, d] = iso.split('-');
  return `${d}/${m}/${a}`;
}

/** `valorEnTransito` → `Valor en transito`: solo cuando el servidor no manda título de un total. */
export function legible(clave: string): string {
  const t = clave.replace(/([A-Z])/g, ' $1').toLowerCase();
  return t.charAt(0).toUpperCase() + t.slice(1);
}
