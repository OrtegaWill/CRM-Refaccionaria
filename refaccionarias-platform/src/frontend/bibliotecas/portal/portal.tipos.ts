/**
 * Contrato de las rutas de acceso del portal central (SPEC-SYN-003 §6, §8.2 y §8.3; servidor en
 * `Core.Api/Portal/RutasDelPortal.cs`, IT-586 e IT-606). Los nombres se copian del servidor, no se suponen.
 */

/** `POST /sesiones` y `POST /sesiones/segundo-factor`: la marca contra peticiones de otros sitios y el vencimiento. */
export interface EntradaAlPortal {
  readonly marca: string;
  readonly venceEn: string;
}

/** `GET /sesiones/actual` (IT-645): la sesión de la cookie al recargar. No rota la sesión. */
export interface SesionActualDelPortal {
  readonly marca: string;
  readonly nivel: Exclude<NivelDelPortal, 'fuera'>;
  readonly venceEn: string;
}

/** `POST /invitaciones/aceptar` (201): el secreto y el enlace `otpauth` se muestran una sola vez. */
export interface InvitacionAceptada {
  readonly usuarioId: string;
  readonly correo: string;
  readonly secreto: string;
  readonly enlace: string;
}

/** Un elemento de `GET /yo/sesiones`. */
export interface SesionAbierta {
  readonly id: string;
  readonly creadoEn: string;
  readonly ultimoUsoEn: string;
  readonly venceEn: string;
  readonly direccion: string | null;
  readonly navegador: string | null;
  readonly actual: boolean;
}

/** El segundo factor se pasa con un código de la aplicación o con uno de recuperación, nunca con los dos. */
export type CodigoDeSegundoFactor =
  { readonly codigo: string } | { readonly codigoRecuperacion: string };

/** Qué tan completa está la sesión del portal en esta pestaña (en memoria, D1). */
export type NivelDelPortal = 'fuera' | 'contrasena' | 'completa';

/** Un error ya traducido. `estado` 0 es falta de red. */
export interface ErrorDelPortal {
  readonly estado: number;
  readonly codigo?: string;
  readonly mensaje: string;
  /** Mensajes por campo (`nombre`, `contrasena`) cuando el servidor los da. */
  readonly campos?: Readonly<Record<string, string>>;
}

export type ResultadoDelPortal<T> =
  { readonly ok: true; readonly valor: T } | { readonly ok: false; readonly error: ErrorDelPortal };
