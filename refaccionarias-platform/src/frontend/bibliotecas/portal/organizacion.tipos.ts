/**
 * Contrato de empresas, sucursales, enlace e invitación del portal (SPEC-SYN-003 §6 y §7.1; IT-614). Los nombres se copian
 * del servidor (`EmpresaDto` y `SucursalDto` en `Core.Aplicacion/Respuestas.cs`; `RutasDeEmpresasDelPortal.cs`,
 * `RutasDelPortalDeSincronizacion.cs` y `RutasDelPortal.InvitarAsync`), no se suponen (L4).
 */

/** Un elemento de `GET /empresas`. */
export interface Empresa {
  readonly id: string;
  readonly organizacionId: string;
  readonly razonSocial: string;
  readonly identificadorFiscal: string;
  readonly moneda: string;
  readonly zonaHoraria: string;
  readonly preciosConImpuesto: boolean;
  readonly activo: boolean;
  readonly version: number;
}

/** Cuerpo de `POST /empresas`; `PUT /empresas/{id}` lo manda completo con `version` (el servidor valida todo). */
export interface DatosDeEmpresa {
  readonly razonSocial: string;
  readonly identificadorFiscal: string;
  readonly moneda: string;
  readonly zonaHoraria: string;
  readonly preciosConImpuesto: boolean;
}

export type EstadoDeSucursal = 'activa' | 'suspendida' | 'baja';

/** Un elemento de `GET /sucursales`. `zonaHoraria` nula: hereda la de su empresa (`zonaEfectiva`). */
export interface Sucursal {
  readonly id: string;
  readonly empresaId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly estado: EstadoDeSucursal | string;
  readonly version: number;
  readonly zonaHoraria: string | null;
  readonly zonaEfectiva: string | null;
}

/** Cuerpo de `POST /sucursales`. */
export interface AltaDeSucursal {
  readonly empresaId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly zonaHoraria: string | null;
}

/** Cuerpo de `PUT /sucursales/{id}` (sin `version`, que agrega el servicio). El código no se edita. */
export interface CambioDeSucursal {
  readonly nombre: string;
  readonly zonaHoraria: string | null;
}

/** `{ modo }` de `POST /sucursales/{id}/codigo-enlace` (`ReglasDelEnlace.Adoptar` y `Nueva`). */
export type ModoDeEnlace = 'adoptar' | 'nueva';

/** Respuesta del código de enlace: se muestra una sola vez. */
export interface CodigoDeEnlace {
  readonly enlaceId: string;
  readonly codigo: string;
  readonly modo: ModoDeEnlace;
  readonly venceEn: string;
}

/** Respuesta de suspender y revocar (`EstadoDeEnlaceDto`). */
export interface EstadoDeEnlace {
  readonly enlaceId: string;
  readonly sucursalId: string;
  readonly estado: string;
  readonly version: number;
}

/**
 * Un elemento de `GET /sucursales/estado` (`EstadoDeSucursalDto` en `Sincronizacion.Aplicacion/EstadoDeSucursales.cs`;
 * IT-651 e IT-652). El nombre llega solo de las sucursales que `syn.estado.consultar` deja ver. Lo que la sucursal no ha informado llega nulo, nunca cero. `disco` y `respaldo` aún no tienen forma definida
 * (la sucursal los envía nulos).
 */
export interface EstadoInformado {
  readonly sucursalId: string;
  readonly nombre: string;
  readonly estado: string;
  readonly enlace: string | null;
  readonly ultimaLlamada: string | null;
  readonly version: string | null;
  readonly pendientes: number | null;
  readonly disco: unknown;
  readonly respaldo: unknown;
  readonly desfaseSegundos: number | null;
  readonly desfaseMarcado: boolean;
  readonly alerta: string | null;
  readonly alertaEn: string | null;
  readonly recibidoHasta: number | null;
  readonly aplicadoHasta: number | null;
  readonly revisionesAbiertas: number;
}

/** `POST /invitaciones` (201): el código se muestra una sola vez. */
export interface InvitacionEmitida {
  readonly id: string;
  readonly codigo: string;
  readonly venceEn: string;
}
