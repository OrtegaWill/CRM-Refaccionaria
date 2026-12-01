/**
 * `reautenticacion`: la sesión venció (las 10 horas o una renovación rechazada, DEC-085) pero la
 * aplicación sigue en pantalla con lo capturado; pide la contraseña del mismo usuario (DEC-088 a).
 * No hay tokens en ese estado.
 */
export type EstadoSesion = 'sin-sesion' | 'activa' | 'bloqueada' | 'reautenticacion';

/** Por qué no hay sesión: lo usa la pantalla de inicio para explicarlo. */
export type MotivoCierre = 'usuario' | 'vencida' | 'terminal';

export type FalloInicio = 'credenciales' | 'terminal' | 'sin-red' | 'servidor';

export type ResultadoInicio =
  | { readonly correcto: true; readonly debeCambiarContrasena: boolean }
  | { readonly correcto: false; readonly fallo: FalloInicio; readonly mensaje: string };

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
}

/** Resultado de cambiar la contraseña obligatoria. `sin-ruta`: el servidor aún no la ofrece. */
export type ResultadoCambio =
  | { readonly correcto: true }
  | { readonly correcto: false; readonly fallo: 'sin-ruta'; readonly mensaje: string };
