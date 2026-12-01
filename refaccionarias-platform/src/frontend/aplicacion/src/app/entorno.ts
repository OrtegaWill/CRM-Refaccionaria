import type { Entorno } from '@nucleo';

/**
 * Entorno de producción. Sin token de terminal: el enrolamiento de terminales llega con SYN y
 * hasta entonces un servidor de producción rechaza el inicio de sesión desde aquí (403). La
 * configuración «development» de angular.json sustituye este archivo por entorno.desarrollo.ts
 * (IT-012, criterio 9; la herramienta `salida` comprueba que el token no llegó al paquete).
 */
export const entorno: Entorno = {
  urlApi: '/api/v1',
  tokenTerminal: null,
  // VALOR DE PRUEBA: los minutos de inactividad son un dato del negocio pendiente (SPEC-CORE-001).
  minutosInactividad: 15,
  // Apagada hasta que 4p publique la ruta de cambio de contraseña (IT-013).
  cambioContrasenaHabilitado: false,
};
