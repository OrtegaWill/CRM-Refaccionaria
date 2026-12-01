/**
 * Textos de la sesión. El de credenciales es el del catálogo de API (tipo `autenticacion`) y es el
 * mismo para usuario inexistente, contraseña mala, cuenta bloqueada o sin asignación: no revela
 * quién existe (catalogo-api §1).
 */
export const MENSAJE_CREDENCIALES = 'Credenciales o acceso no válidos.';
export const MENSAJE_TERMINAL =
  'Esta terminal no está autorizada para operar en esta sucursal. Pide al administrador que la autorice.';
export const MENSAJE_SIN_RED =
  'No hay conexión con el servidor de la sucursal. Revisa la red e inténtalo de nuevo.';
export const MENSAJE_SERVIDOR =
  'No se pudo completar la operación por un problema del servidor. Inténtalo de nuevo; si sigue, avisa al administrador.';
export const MENSAJE_SESION_VENCIDA = 'Tu sesión terminó. Inicia sesión de nuevo.';
export const MENSAJE_SIN_PERMISO = 'No tienes permiso para realizar esta acción.';
export const MENSAJE_CAMBIO_POR_ADMINISTRADOR =
  'Tu contraseña debe cambiarse antes de trabajar, pero este cambio todavía no se puede hacer desde aquí. Pide al administrador que la cambie y vuelve a iniciar sesión.';
