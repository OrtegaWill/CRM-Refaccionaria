import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideRouter } from '@angular/router';
import {
  ENTORNO,
  InactividadServicio,
  TemaServicio,
  interceptorSesion,
  provideFormatoMexico,
} from '@nucleo';
import { routes } from './app.routes';
import { entorno } from './entorno';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    { provide: ENTORNO, useValue: entorno },
    provideHttpClient(withInterceptors([interceptorSesion])),
    // LOCALE_ID es-MX y datos regionales (IT-002, N-2).
    provideFormatoMexico(),
    // Aplica el tema guardado antes del primer dibujo y deja armado el bloqueo por inactividad.
    provideAppInitializer(() => {
      inject(TemaServicio);
      inject(InactividadServicio);
    }),
  ],
};
