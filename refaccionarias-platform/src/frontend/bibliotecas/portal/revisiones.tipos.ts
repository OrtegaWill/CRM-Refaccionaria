/** Contrato de la cola de revisión del portal (`RevisionDto` en `Sincronizacion.Aplicacion/ColaDeRevision.cs`; IT-654). */
export interface Revision {
  readonly id: string;
  readonly sucursalId: string;
  readonly operacionId: string;
  readonly primeraSecuencia: number;
  readonly ultimaSecuencia: number;
  readonly estado: string;
  readonly motivo: string;
  readonly referenciaTipo: string | null;
  readonly referenciaId: string | null;
  readonly detalle: string | null;
  readonly intentos: number;
  readonly detenidaEn: string;
  readonly resolucion: string | null;
  readonly resueltoPor: string | null;
  readonly resueltoEn: string | null;
  readonly nota: string | null;
  readonly version: number;
}

export type AccionDeRevision = 'reintentar' | 'descartar';

export interface FiltroDeRevisiones {
  readonly sucursalId?: string;
  readonly motivo?: string;
}
