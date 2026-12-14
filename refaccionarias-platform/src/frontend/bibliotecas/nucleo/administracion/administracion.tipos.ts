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

export type EstadoDeAcceso = 'activa' | 'cerrada' | 'rechazada';

/**
 * Una fila de `GET /core/usuarios/{id}/accesos` (SPEC-CORE-001 §5.1): una sesión o un intento rechazado. `estado` es el
 * guardado: `activa` no indica que alguien esté conectado.
 */
export interface Acceso {
  readonly id: string;
  readonly usuarioId: string;
  readonly sucursalId: string | null;
  readonly estado: EstadoDeAcceso;
  readonly motivo: string | null;
  /** La del inicio o del intento. */
  readonly fecha: string;
  readonly cerradaEn: string | null;
  readonly dispositivoId: string | null;
}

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
  /** La zona IANA propia; `null` si hereda la de la empresa (IT-476). */
  readonly zonaHoraria?: string | null;
  /** La que rige: la propia o, si no la hay, la de la empresa (IT-476). */
  readonly zonaEfectiva?: string;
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

// ---- licencia (SPEC-SYN-004 §8; IT-630) ----

export interface DerechoDeLicencia {
  readonly tipo: 'modulo' | 'limite' | 'servicio';
  readonly codigo: string;
  readonly alcance: {
    readonly nivel: 'organizacion' | 'empresa' | 'sucursal';
    readonly id: string;
  };
  /** `null`: sin tope (o no aplica, en un módulo). */
  readonly valor: number | null;
  /** `null`: el código no se cuenta o no se pudo contar. No es cero. */
  readonly usado: number | null;
  readonly modalidad: 'renta' | 'pagoUnico' | 'prueba' | 'cortesia';
  readonly desde: string;
  readonly hasta: string | null;
  readonly graciaDias: number;
  readonly estado: 'por_iniciar' | 'vigente' | 'por_vencer' | 'en_gracia' | 'vencido';
}

export interface AvisoDeLicencia {
  readonly codigo: string;
  readonly mensaje: string;
}

export interface LicenciaDeSucursal {
  readonly estado: 'activa' | 'sin_licencia';
  readonly numero: number | null;
  readonly organizacion: string;
  readonly derechos: readonly DerechoDeLicencia[];
  readonly avisos: readonly AvisoDeLicencia[];
  readonly reloj: {
    readonly lectura: 'normal' | 'atrasado' | 'dudoso';
    readonly fechaEfectiva: string | null;
    readonly ultimaHoraConfiable: string | null;
    readonly mayorHoraVista: string | null;
    readonly diasOperados: number;
    readonly dudoso: boolean;
  };
  readonly contacto: string | null;
}

/** `POST /core/licencia/comprobar`: lo que traería el archivo, sin instalarlo. */
export interface ComprobacionDeLicencia {
  readonly numero: number;
  readonly organizacion: string;
  readonly emitidaEn: string;
  readonly derechos: readonly DerechoDeLicencia[];
  readonly contacto: string;
}
