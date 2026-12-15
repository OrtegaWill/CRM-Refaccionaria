import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideFormatoMexico } from '@nucleo/formato/formato';
import { PortalServicio, interceptorDelPortal, rutasDelPortal } from '@portal';

/**
 * Arranque del portal central (IT-635; SPEC-SYN-003 §6, §8 y §11). Aplicación aparte de la sucursal: solo el
 * interceptor del portal, sin la sesión ni la autorización de la sucursal y sin trabajador de servicio. La marca vive en
 * memoria: al arrancar, antes de la primera navegación, se pide a `GET /sesiones/actual` (IT-645), así que recargar no
 * obliga a entrar de nuevo.
 */
export const configuracionDelPortal: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(rutasDelPortal),
    provideHttpClient(withInterceptors([interceptorDelPortal])),
    provideFormatoMexico(),
    provideAppInitializer(() => inject(PortalServicio).restaurar()),
  ],
};
