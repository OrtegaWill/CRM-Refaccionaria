import type { EstadoDeSolicitudRed } from '@nucleo/inventarios';

export const ETIQUETA_DE_SOLICITUD_RED: Readonly<Record<EstadoDeSolicitudRed, string>> = {
  solicitada: 'Solicitada',
  atendida: 'Atendida',
  cancelada: 'Cancelada',
  rechazada: 'Rechazada',
};

export const TONO_DE_SOLICITUD_RED: Readonly<
  Record<EstadoDeSolicitudRed, 'informacion' | 'advertencia' | 'correcto' | 'neutra'>
> = {
  solicitada: 'advertencia',
  atendida: 'correcto',
  cancelada: 'neutra',
  rechazada: 'neutra',
};
