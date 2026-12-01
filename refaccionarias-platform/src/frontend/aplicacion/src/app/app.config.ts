import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideRouter } from '@angular/router';
import { DispositivoServicio } from '@nucleo/dispositivo/dispositivo.servicio';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { provideFormatoMexico } from '@nucleo/formato/formato';
import { interceptorSesion } from '@nucleo/sesion/sesion.interceptor';
import { TemaServicio } from '@nucleo/tema/tema.servicio';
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
