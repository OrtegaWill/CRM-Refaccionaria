import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideRouter } from '@angular/router';
import {
  DispositivoServicio,
  ENTORNO,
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
    // Aplica el tema guardado antes del primer dibujo. No hay bloqueo por inactividad (DEC-092).
    provideAppInitializer(() => {
      inject(TemaServicio);
    }),
    // Con la bandera `pcConParDeClaves`, lee la identidad de la PC de IndexedDB antes del primer dibujo (IT-017).
    provideAppInitializer(() => inject(DispositivoServicio).cargar()),
  ],
};
