/**
 * Textos de la sesión. El de credenciales es el del catálogo de API (tipo `autenticacion`) y es el
 * mismo para usuario inexistente, contraseña mala, cuenta bloqueada o sin asignación: no revela
 * quién existe (catalogo-api §1).
 */
export const MENSAJE_CREDENCIALES = 'Credenciales o acceso no válidos.';
export const MENSAJE_TERMINAL =
  'Esta terminal no está autorizada para operar en esta sucursal. Pida al administrador que la autorice.';
export const MENSAJE_SIN_RED =
  'No hay conexión con el servidor de la sucursal. Revise la red e inténtelo de nuevo.';
export const MENSAJE_SERVIDOR =
  'No se pudo completar la operación por un problema del servidor. Inténtelo de nuevo; si sigue, avise al administrador.';
export const MENSAJE_SESION_VENCIDA = 'Su sesión terminó. Inicie sesión de nuevo.';
export const MENSAJE_SIN_PERMISO = 'No tienes permiso para realizar esta acción.';
/** 403 `syn.dispositivo.modulo_no_admitido` (BR-SYN-003): no es falta de permiso de la persona, es el tipo de esta PC. */
export const CODIGO_MODULO_NO_ADMITIDO = 'syn.dispositivo.modulo_no_admitido';
export const MENSAJE_MODULO_NO_ADMITIDO =
  'Esta PC no abre ese módulo. Úselo desde otra PC de la sucursal o pida al administrador que cambie el tipo de esta PC.';
export const MENSAJE_CONTRASENA_ACTUAL = 'La contraseña actual no es correcta.';
export const MENSAJE_BLOQUEO_TEMPORAL =
  'Su cuenta está bloqueada de forma temporal. Inténtelo más tarde.';
/** Base del 422 `datos_invalidos`: el motivo concreto lo pone el servidor (no se contradice su política de largo). */
export const MENSAJE_CONTRASENA_NUEVA = 'La contraseña nueva no es válida.';
/** Reautenticación rechazada con 401: puede ser la contraseña o un acceso que ya no está disponible (sucursal suspendida o de baja); el servidor no lo distingue. */
export const MENSAJE_ACCESO_NO_DISPONIBLE =
  'No se pudo reanudar la sesión. Revise su contraseña; si es correcta, su acceso puede no estar disponible por ahora. Avise al administrador.';
/** Terminal revocada con la sesión abierta (DEC-090): lo capturado se conserva. */
export const MENSAJE_TERMINAL_REVOCADA =
  'Esta PC ya no está autorizada para operar. Lo que usted tenía capturado se conserva en pantalla, pero no se puede continuar desde aquí. Avise al administrador para que la autorice.';
/** Intentos que quedan al desbloquear (IT-015, `intentosRestantes`). */
export function mensajeIntentosRestantes(restantes: number): string {
  return restantes === 1
    ? 'La contraseña no es correcta. Te queda 1 intento antes de que se bloquee tu cuenta.'
    : `La contraseña no es correcta. Te quedan ${restantes} intentos antes de que se bloquee tu cuenta.`;
}
/** Con 0 intentos la cuenta queda bloqueada: la salida es el administrador (IT-016, criterio 6). */
export const MENSAJE_CUENTA_BLOQUEADA =
  'Tu cuenta quedó bloqueada por demasiados intentos. Avisa al administrador para que te ayude a seguir.';

/** Falla al borrar la identidad de la PC (IT-017): se dice y no se finge el borrado. Vive aquí para que el inicio de sesión no importe la pantalla de terminal no autorizada (paquete inicial). */
export const MENSAJE_NO_SE_PUDO_BORRAR =
  'No se pudo borrar la identidad de esta computadora en el navegador. Inténtelo de nuevo; si sigue, cierre la sesión y avise al administrador.';
