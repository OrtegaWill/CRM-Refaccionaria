import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  inject,
  Injector,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideRouter } from '@angular/router';
import {
  PRESENTADOR_DE_AUTORIZACION,
  interceptorAutorizacion,
} from '@nucleo/autorizacion/autorizacion.interceptor';
import { DispositivoServicio } from '@nucleo/dispositivo/dispositivo.servicio';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { provideFormatoMexico } from '@nucleo/formato/formato';
import { interceptorSesion } from '@nucleo/sesion/sesion.interceptor';
import { TemaServicio } from '@nucleo/tema/tema.servicio';
import { crearPresentador } from './autorizacion/presentador';
import { routes } from './app.routes';
import { entorno } from './entorno';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    { provide: ENTORNO, useValue: entorno },
    // El diálogo del 428 (IT-020) se carga solo cuando hace falta; con la bandera `core002` apagada nunca.
    {
      provide: PRESENTADOR_DE_AUTORIZACION,
      useFactory: () => crearPresentador(inject(Injector)),
    },
    provideHttpClient(withInterceptors([interceptorAutorizacion, interceptorSesion])),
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
