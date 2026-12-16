/**
 * Contrato de emergencias del portal (propuesta de enmienda a SPEC-SYN-005 §5 bis; IT-679a e IT-679b). Los nombres se
 * copian del servidor (`RutasDeEmergenciaDelPortal.cs` y `Core.Api/Emergencia/RutasDeCredencialDeEmergenciaDelPortal.cs`;
 * `catalogo-api.md`, sección del portal), no se suponen (L4). La credencial nunca trae su resumen.
 */

/** `ordenSuspender` de una fila de `GET /emergencias`: la orden `suspenderVenta` de la emergencia abierta. */
export interface OrdenSuspenderDeLista {
  readonly estado: string;
  readonly entregadaEn: string | null;
}

/** Un elemento de `GET /emergencias`: una fila por sucursal. `estado` ∈ `normal`, `emergencia`, `conciliando`. */
export interface EstadoDeEmergencia {
  readonly sucursalId: string;
  readonly nombre: string;
  readonly estado: string;
  readonly emergenciaId: string | null;
  readonly epoca: number | null;
  readonly abiertaEn: string | null;
  readonly ultimoLatidoEn: string | null;
  readonly ordenSuspender: OrdenSuspenderDeLista | null;
}

/** `GET /emergencias/{id}`. `pasos` va vacío hasta que exista la conciliación. */
export interface DetalleDeEmergencia {
  readonly id: string;
  readonly sucursalId: string;
  readonly nombre: string | null;
  readonly estado: string;
  readonly epoca: number;
  readonly motivo: string;
  readonly abiertaPor: string;
  readonly abiertaEn: string;
  readonly ultimoLatidoVisto: string | null;
  readonly cerradaPor: string | null;
  readonly cerradaEn: string | null;
  readonly resultadoVerificacion: string | null;
  readonly ordenSuspender: {
    readonly id: string;
    readonly estado: string;
    readonly entregadaEn: string | null;
  };
  readonly pasos: readonly unknown[];
}

/** 201 de `POST /sucursales/{id}/emergencia`. */
export interface EmergenciaAbierta {
  readonly id: string;
  readonly sucursalId: string;
  readonly estado: string;
  readonly epoca: number;
  readonly motivo: string;
  readonly abiertaPor: string;
  readonly abiertaEn: string;
  readonly ultimoLatidoVisto: string | null;
  readonly ordenSuspender: { readonly id: string };
}

/** 202 de `POST /emergencias/{id}/cerrar`. */
export interface CierrePedido {
  readonly id: string;
  readonly sucursalId: string;
  readonly estado: string;
  readonly cerradaPor: string | null;
}

/** Un elemento de `GET /sucursales/{id}/credenciales-emergencia` (activas y de baja). Sin resumen. */
export interface CredencialDeEmergencia {
  readonly usuarioId: string;
  readonly nombreAcceso: string;
  readonly estado: string;
  readonly altaEn: string;
  readonly altaPor: string;
  readonly actualizadaEn: string | null;
  readonly actualizadaPor: string | null;
}

/** 200 de `PUT` y `DELETE …/credenciales-emergencia/{usuarioId}`. */
export interface CredencialCambiada {
  readonly usuarioId: string;
  readonly sucursalId: string;
  readonly estado: string;
  readonly version: number;
}
