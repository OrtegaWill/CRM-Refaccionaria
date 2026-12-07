/** Contrato de `/core/avisos` (SPEC-CORE-003 §5, IT-418). */
export type SeveridadDeAviso = 'informativa' | 'advertencia' | 'critica';

export interface EnlaceDeAviso {
  readonly tipo: string;
  readonly id: string;
}

export interface Aviso {
  readonly id: string;
  readonly tipo: string;
  readonly titulo: string;
  readonly mensaje: string;
  readonly severidad: SeveridadDeAviso | string;
  readonly creadoEn: string;
  readonly leido: boolean;
  readonly enlace: EnlaceDeAviso | null;
}

export interface ResumenDeAvisos {
  readonly noLeidos: number;
  readonly criticosNoLeidos: number;
}

export interface ConsultaDeAvisos {
  readonly pagina: number;
  readonly tamano: number;
  readonly leido?: boolean;
  readonly severidad?: string;
}
