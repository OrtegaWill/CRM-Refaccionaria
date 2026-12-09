import type { EstadoDeEntrante } from '@nucleo/inventarios';

export const ETIQUETA_DE_ENTRANTE: Readonly<Record<EstadoDeEntrante, string>> = {
  enviado: 'Por recibir',
  recibidoParcial: 'Recibido parcial',
  recibido: 'Recibido',
  cerrado: 'Cerrado',
};

export const TONO_DE_ENTRANTE: Readonly<
  Record<EstadoDeEntrante, 'informacion' | 'advertencia' | 'correcto' | 'neutra'>
> = {
  enviado: 'informacion',
  recibidoParcial: 'advertencia',
  recibido: 'correcto',
  cerrado: 'neutra',
};
