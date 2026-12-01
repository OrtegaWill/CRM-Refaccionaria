/**
 * Contratos de la administración de CORE tal como los responde el servidor (IT-011, catalogo-api §2;
 * IT-015, «Contratos nuevos»). Los valores enumerados viajan como texto en camelCase.
 */

/** Respuesta de toda lista: `datos`, `pagina`, `tamano` y `total` (catalogo-api §1). */
export interface Pagina<T> {
  readonly datos: readonly T[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

export type EstadoUsuario = 'activo' | 'bloqueado' | 'desactivado';

export interface Usuario {
  readonly id: string;
  readonly organizacionId: string;
  readonly nombreAcceso: string;
  readonly nombre: string;
  readonly estado: EstadoUsuario;
  readonly debeCambiarContrasena: boolean;
  readonly version: number;
}

export type TipoAlcance = 'organizacion' | 'empresa' | 'sucursal';

export interface Asignacion {
  readonly id: string;
  readonly usuarioId: string;
  readonly rolId: string;
  readonly tipoAlcance: TipoAlcance;
  readonly alcanceId: string;
}

/** Cambios de estado de un usuario: cada uno es `POST /core/usuarios/{id}/<accion>`. */
export type AccionDeUsuario = 'bloquear' | 'desbloquear' | 'desactivar' | 'reactivar';

/** Alta de usuario; `contrasena` solo viaja cuando el administrador la captura (sin IT-015). */
export interface DatosDeUsuarioNuevo {
  readonly nombreAcceso: string;
  readonly nombre: string;
  readonly contrasena?: string;
}

/** Respuesta de `POST /core/usuarios/{id}/restablecer-contrasena` (IT-015). */
export interface ContrasenaTemporal {
  readonly contrasenaTemporal: string;
  readonly venceEn: string;
}

/** Alta: el usuario y, si el servidor generó una temporal (IT-015), esa temporal. */
export type UsuarioCreado = Usuario & Partial<ContrasenaTemporal>;

export interface Rol {
  readonly id: string;
  readonly empresaId: string | null;
  readonly nombre: string;
  readonly esSemilla: boolean;
  readonly version: number;
}

export interface PermisoDeRol {
  readonly permiso: string;
  readonly limite: number | null;
}

export interface RolDetalle extends Rol {
  readonly permisos: readonly PermisoDeRol[];
}

/** Entrada del catálogo de permisos (`GET /core/permisos`); `admiteLimite` dice si acepta tope. */
export interface PermisoDelCatalogo {
  readonly codigo: string;
  readonly modulo: string;
  readonly descripcion: string;
  readonly admiteLimite: boolean;
}

export interface DatosDeRol {
  readonly nombre: string;
  readonly permisos: readonly PermisoDeRol[];
}

export type EstadoSucursal = 'activa' | 'suspendida' | 'baja';

export interface Sucursal {
  readonly id: string;
  readonly empresaId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly estado: EstadoSucursal;
  readonly version: number;
}

export type AccionDeSucursal = 'suspender' | 'reactivar' | 'baja';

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

export type DatosDeEmpresa = Omit<Empresa, 'id' | 'organizacionId' | 'activo' | 'version'>;

export interface Organizacion {
  readonly id: string;
  readonly nombre: string;
  readonly activo: boolean;
  readonly version: number;
}
