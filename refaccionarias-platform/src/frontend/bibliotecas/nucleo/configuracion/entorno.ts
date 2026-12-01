import { InjectionToken } from '@angular/core';

/**
 * Configuración del entorno que la aplicación entrega al núcleo. La aplicación la fija en
 * `entorno.ts`; solo la compilación de desarrollo la sustituye por `entorno.desarrollo.ts`
 * (angular.json, fileReplacements), y por eso el token de terminal de desarrollo nunca entra en
 * la compilación de producción (IT-012, criterio 9).
 */
export interface Banderas {
  /**
   * El servidor genera la contraseña inicial del usuario nuevo y la entrega una sola vez (IT-015).
   * Apagada: el administrador captura la contraseña inicial, como en IT-011.
   */
  readonly contrasenaInicialGeneradaPorServidor: boolean;
  /**
   * El desbloqueo de pantalla usa `POST /core/sesiones/verificar` y muestra los intentos que quedan
   * (IT-015). Apagada hasta que IT-015 esté integrada: el desbloqueo abre una sesión nueva.
   */
  readonly verificarParaDesbloquear: boolean;
  /**
   * La PC se identifica con un par de claves (IT-017, SYN-001a, ADR-016): se activa con un código,
   * firma un desafío al iniciar y renovar la sesión, y `X-Dispositivo` lleva su `dispositivoId`.
   * Apagada: todo sigue como antes, con el token de terminal de desarrollo. Se enciende cuando el
   * servidor de SYN-001a esté integrado.
   */
  readonly pcConParDeClaves: boolean;
}

export interface Entorno {
  /** Ruta base de la API, sin barra final (por ejemplo `/api/v1`). */
  readonly urlApi: string;
  /**
   * Token de la terminal para el encabezado `X-Dispositivo`. `null` en producción: el
   * enrolamiento de terminales llega con SYN. Con la bandera `pcConParDeClaves` encendida ya no se
   * usa: el encabezado lleva el `dispositivoId` de la PC. Nunca se escribe en el navegador.
   */
  readonly tokenTerminal: string | null;
  /** Banderas de contratos que dependen de otra iteración del servidor. Ausentes: todas apagadas. */
  readonly banderas?: Partial<Banderas>;
}

export const ENTORNO = new InjectionToken<Entorno>('ENTORNO');
