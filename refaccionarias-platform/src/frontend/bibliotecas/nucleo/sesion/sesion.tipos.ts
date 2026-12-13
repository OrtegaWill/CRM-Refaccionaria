/**
 * `reautenticacion`: la sesión venció (las 10 horas o una renovación rechazada, DEC-085) pero la
 * aplicación sigue en pantalla con lo capturado; pide la contraseña del mismo usuario (DEC-088 a).
 * No hay tokens en ese estado.
 *
 * `terminal-no-autorizada`: el servidor rechazó la terminal (403, DEC-090). Tampoco hay tokens; la
 * pantalla y lo capturado se conservan, pero no se puede reautenticar: solo se sale con el cierre
 * explícito.
 */
export type EstadoSesion =
  'sin-sesion' | 'activa' | 'bloqueada' | 'reautenticacion' | 'terminal-no-autorizada';

/** Por qué no hay sesión: lo usa la pantalla de inicio para explicarlo. */
export type MotivoCierre = 'usuario' | 'vencida' | 'terminal';

/** `cancelado`: la sesión se cerró mientras la respuesta venía en camino; se ignora y no hay nada que mostrar. */
export type FalloInicio =
  'credenciales' | 'terminal' | 'sin-red' | 'servidor' | 'cancelado' | 'cuenta-bloqueada';

export type ResultadoInicio =
  | { readonly correcto: true; readonly debeCambiarContrasena: boolean }
  | {
      readonly correcto: false;
      readonly fallo: FalloInicio;
      readonly mensaje: string;
      /** Solo en el desbloqueo con `verificarParaDesbloquear` (IT-015): intentos que quedan antes del bloqueo. */
      readonly intentosRestantes?: number;
      /** Solo con `fallo: 'terminal'` y la bandera `pcConParDeClaves`: por qué el servidor no autoriza a la PC. */
      readonly motivo?: 'suspendida' | 'revocada' | 'no-reconocida';
    };

/** Resultado de intentar renovar: `sin-red` no cierra la sesión, `rechazada` sí. */
export type ResultadoRenovacion = 'renovada' | 'rechazada' | 'sin-red';

/** Respuesta de `POST /core/sesiones/renovar` y parte de la de inicio (RutasDeSesion). */
export interface RespuestaTokens {
  readonly tipoToken: string;
  readonly tokenAcceso: string;
  readonly accesoVenceEn: string;
  readonly tokenRenovacion: string;
  readonly renovacionVenceEn: string;
}

export interface RespuestaInicio {
  readonly sesionId: string;
  readonly usuarioId: string;
  readonly sucursalId: string;
  readonly debeCambiarContrasena: boolean;
  readonly tokens: RespuestaTokens;
}

/** Cuerpo de error de catalogo-api §1. */
export interface CuerpoError {
  readonly tipo?: string;
  readonly codigo?: string;
  readonly mensaje?: string;
  readonly correlacion?: string;
  readonly detalle?: readonly { readonly campo?: string; readonly mensaje?: string }[];
  /** Solo en el 401 de `POST /core/sesiones/verificar` (IT-015). */
  readonly intentosRestantes?: number;
}

/** Un permiso de la sesión (`GET /core/sesiones/permisos`); `limite` es el tope del permiso, si lo tiene. */
export interface PermisoConcedido {
  readonly permiso: string;
  readonly limite: unknown;
}

/** Contexto de la sesión (`GET /core/sesiones/contexto`, IT-492): solo sesión, sin permiso. */
export interface ContextoDeSesion {
  readonly empresa: { readonly id: string; readonly nombre: string };
  readonly sucursal: {
    readonly id: string;
    readonly codigo: string;
    readonly nombre: string;
    /** Zona IANA efectiva (IT-562): con ella se sabe qué día es «hoy». Un servidor anterior no la manda. */
    readonly zonaHoraria?: string;
  };
}

export interface RespuestaPermisos {
  readonly permisos: readonly PermisoConcedido[];
  /**
   * Módulos que esta PC admite según su tipo (IT-026, DEC-125): códigos como `cat` o `ter`, o `["*"]` si admite todos.
   * CORE y SYN no hace falta que aparezcan. Un servidor que no lo manda se trata como «todos».
   */
  readonly modulosDeLaPc?: readonly string[];
}

/** Por qué no se pudo cambiar la contraseña (`POST /core/sesiones/contrasena`). */
export type FalloCambio =
  'contrasena-actual' | 'bloqueo' | 'datos' | 'politica' | 'sin-red' | 'servidor';

export type ResultadoCambio =
  | { readonly correcto: true }
  | { readonly correcto: false; readonly fallo: FalloCambio; readonly mensaje: string };
