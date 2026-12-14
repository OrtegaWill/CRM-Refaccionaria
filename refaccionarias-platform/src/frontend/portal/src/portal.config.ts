import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideFormatoMexico } from '@nucleo/formato/formato';
import { interceptorDelPortal, rutasDelPortal } from '@portal';

/**
 * Arranque del portal central (IT-635; SPEC-SYN-003 §6, §8 y §11). Aplicación aparte de la sucursal: solo el
 * interceptor del portal, sin la sesión ni la autorización de la sucursal y sin trabajador de servicio. La marca vive en
 * memoria (al recargar se entra de nuevo).
 */
export const configuracionDelPortal: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(rutasDelPortal),
    provideHttpClient(withInterceptors([interceptorDelPortal])),
    provideFormatoMexico(),
  ],
};
