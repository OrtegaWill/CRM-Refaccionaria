/** `GET /tal/garantias` (SPEC-TAL-004 §6.1 punto 10). `activa` la calcula el servidor; la pantalla no vence nada. */
export interface GarantiaConsultada {
  readonly id: string;
  readonly ordenId: string;
  readonly folio: string;
  readonly unidadId: string;
  readonly lineaId: string;
  readonly tipo: 'manoObra' | 'refaccion';
  readonly descripcion: string;
  readonly desde: string;
  readonly vigenteHastaFecha?: string;
  readonly vigenteHastaUso?: number;
  readonly activa: boolean;
  readonly motivoInactiva?: string | null;
  readonly condiciones?: string | null;
}

export interface PaginaDeGarantias {
  readonly datos: readonly GarantiaConsultada[];
  readonly total: number;
}
