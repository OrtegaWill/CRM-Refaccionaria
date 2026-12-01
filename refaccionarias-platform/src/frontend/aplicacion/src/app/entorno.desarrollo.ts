import type { Entorno } from '@nucleo';

/**
 * Entorno de desarrollo (`ng serve`, `ng test`). El token de terminal es el FICTICIO del ejemplo
 * del servidor (src/backend/desarrollo/.env.ejemplo, `Plataforma__Dispositivo__Desarrollo__Token`);
 * si usted puso otro en su `.env`, cámbielo aquí SIN subirlo. Este archivo solo se compila con la
 * configuración «development»: la de producción usa entorno.ts, y la herramienta `salida` falla
 * si este valor aparece en el paquete.
 */
export const entorno: Entorno = {
  urlApi: '/api/v1',
  tokenTerminal: 'token-ficticio-de-terminal-de-desarrollo-0001',
  minutosInactividad: 15,
  // Apagada hasta que 4p publique la ruta de cambio de contraseña (IT-013).
  cambioContrasenaHabilitado: false,
};
