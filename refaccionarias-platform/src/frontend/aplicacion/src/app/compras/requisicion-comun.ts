import type { EstadoDeRequisicion } from './requisicion.servicio';

export const ETIQUETA_DE_REQUISICION: Readonly<Record<EstadoDeRequisicion, string>> = {
  registrada: 'Registrada',
  enAtencion: 'En atención',
  atendida: 'Atendida',
  cancelada: 'Cancelada',
  rechazada: 'Rechazada',
};

export const TONO_DE_REQUISICION: Readonly<
  Record<EstadoDeRequisicion, 'informacion' | 'advertencia' | 'correcto' | 'neutra' | 'peligro'>
> = {
  registrada: 'informacion',
  enAtencion: 'advertencia',
  atendida: 'correcto',
  cancelada: 'neutra',
  rechazada: 'peligro',
};

/** Cambiar, cancelar y rechazar solo valen sin nada atendido (SPEC-COM-002 §5.1). */
export const TIPO_DE_MOTIVO_CANCELACION_REQUISICION = 'cancelacionRequisicion';
export const TIPO_DE_MOTIVO_RECHAZO_REQUISICION = 'rechazoRequisicion';
