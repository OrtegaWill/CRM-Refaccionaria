/**
 * Contrato de PCs y órdenes del portal (SPEC-SYN-003 §6, filas PCs y Órdenes; SPEC-SYN-002 §10; IT-656). Los nombres se
 * copian del servidor (`PcDelPortalDto` y `OrdenDelPortalDto` en `Sincronizacion.Aplicacion/PcsYOrdenesDelPortal.cs`,
 * `OrdenEmitidaDto` en `CambiosYOrdenesEnElCentral.cs`), no se suponen (L4).
 */

/** Un elemento de `GET /sucursales/{id}/pcs`. Nunca trae la clave pública ni otro secreto. */
export interface PcDelPortal {
  readonly id: string;
  readonly sucursalId: string;
  readonly nombre: string;
  readonly tipo: string;
  readonly estado: string;
  readonly activadaEn: string | null;
}

/** 202 de `POST /pcs/{id}/suspender|revocar`: la orden emitida (o la igual que seguía pendiente). */
export interface OrdenEmitida {
  readonly id: string;
  readonly sucursalId: string;
  readonly tipo: string;
  readonly estado: string;
  readonly venceEn: string;
}

/** Un elemento de `GET /ordenes` y la respuesta de `DELETE /ordenes/{id}`. `estado` dice `vencida` si pasó su hora. */
export interface OrdenDelPortal {
  readonly id: string;
  readonly sucursalId: string;
  readonly tipo: string;
  readonly estado: string;
  readonly cuerpo: unknown;
  readonly solicitadaPor: string;
  readonly creadaEn: string;
  readonly venceEn: string;
  readonly entregadaEn: string | null;
  readonly resueltaEn: string | null;
  readonly detalle: string | null;
}

export type AccionSobrePc = 'suspender' | 'revocar';

export interface FiltroDeOrdenes {
  readonly sucursalId?: string;
  readonly estado?: string;
}
