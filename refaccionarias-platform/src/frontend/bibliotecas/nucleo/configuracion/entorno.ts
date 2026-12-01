import { InjectionToken } from '@angular/core';

/**
 * Configuración del entorno que la aplicación entrega al núcleo. La aplicación la fija en
 * `entorno.ts`; solo la compilación de desarrollo la sustituye por `entorno.desarrollo.ts`
 * (angular.json, fileReplacements), y por eso el token de terminal de desarrollo nunca entra en
 * la compilación de producción (IT-012, criterio 9).
 */
export interface Entorno {
  /** Ruta base de la API, sin barra final (por ejemplo `/api/v1`). */
  readonly urlApi: string;
  /**
   * Token de la terminal para el encabezado `X-Dispositivo`. `null` en producción: el
   * enrolamiento de terminales llega con SYN. Nunca se escribe en el navegador.
   */
  readonly tokenTerminal: string | null;
  /**
   * Minutos sin actividad para bloquear la pantalla. VALOR DE PRUEBA: el dato del negocio está
   * pendiente (SPEC-CORE-001, pendientes). Con 0 o menos, no hay bloqueo.
   */
  readonly minutosInactividad: number;
  /**
   * Bandera del cambio de contraseña obligatorio. APAGADA (`false` u omitida) hasta que el servidor
   * ofrezca la ruta (iteración 4p) y el catálogo de API fije su contrato: sin ella, la pantalla
   * avisa que el administrador debe cambiarla (IT-013).
   */
  readonly cambioContrasenaHabilitado?: boolean;
}

export const ENTORNO = new InjectionToken<Entorno>('ENTORNO');
