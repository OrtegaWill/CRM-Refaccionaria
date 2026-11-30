import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideRouter } from '@angular/router';
import { TemaServicio } from '@nucleo';
import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    // Aplica el tema guardado antes del primer dibujo.
    provideAppInitializer(() => {
      inject(TemaServicio);
    }),
  ],
};
