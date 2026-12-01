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
  // Apagadas hasta que el servidor (IT-015 y SYN-001a) esté integrado. Para probar `pcConParDeClaves` en desarrollo, enciéndela aquí (ver LEEME).
  banderas: {
    contrasenaInicialGeneradaPorServidor: false,
    verificarParaDesbloquear: false,
    pcConParDeClaves: false,
  },
};
