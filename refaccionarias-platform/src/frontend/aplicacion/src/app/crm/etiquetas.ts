import type { TonoInsignia } from '@ui';
import type { TipoDeInteraccion, VencimientoDeTarea } from '@nucleo/crm';

export const ETIQUETA_TIPO: Readonly<Record<TipoDeInteraccion, string>> = {
  nota: 'Nota',
  llamada: 'Llamada',
  visita: 'Visita',
  mensaje: 'Mensaje',
  queja: 'Queja',
};

export const TIPOS_DE_INTERACCION: readonly TipoDeInteraccion[] = [
  'nota',
  'llamada',
  'visita',
  'mensaje',
  'queja',
];

/** La situación de una tarea abierta: insignia con texto, nunca solo color. El valor lo da el servidor. */
export const SITUACION: Readonly<
  Record<VencimientoDeTarea, { readonly texto: string; readonly tono: TonoInsignia }>
> = {
  vencida: { texto: 'Vencida', tono: 'peligro' },
  hoy: { texto: 'Para hoy', tono: 'advertencia' },
  porVencer: { texto: 'Por vencer', tono: 'informacion' },
  aTiempo: { texto: 'A tiempo', tono: 'neutra' },
};

/** `AAAA-MM-DD` a `dd/MM/AAAA`, sin pasar por `Date` (no hay zona que mueva el día). */
export function fechaCorta(fecha: string | null | undefined): string {
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(fecha ?? '');
  return m ? `${m[3]}/${m[2]}/${m[1]}` : '';
}

/** Ayuda bajo cada campo de texto libre (SPEC-CRM-001 §6.1, punto 8). */
export const AYUDA_DE_TEXTO =
  'Escriba solo lo necesario para dar seguimiento. No anote números de tarjeta, contraseñas ni datos de salud.';
