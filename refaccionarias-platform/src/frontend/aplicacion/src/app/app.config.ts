import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  ErrorHandler,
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
import {
  ActualizacionServicio,
  ManejadorDeErrores,
} from '@nucleo/actualizacion/actualizacion.servicio';
import { DispositivoServicio } from '@nucleo/dispositivo/dispositivo.servicio';
import { EquipoServicio } from '@nucleo/dispositivo/equipo.servicio';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { provideFormatoMexico } from '@nucleo/formato/formato';
import { interceptorSesion } from '@nucleo/sesion/sesion.interceptor';
import { TemaServicio } from '@nucleo/tema/tema.servicio';
import { crearPresentador } from './autorizacion/presentador';
import { routes } from './app.routes';
import { entorno } from './entorno';
import { seccionVehiculoDeUnidad } from './automotriz/seccion-de-unidad';
import { SECCIONES_DE_UNIDAD } from './terceros/secciones-de-unidad';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // IT-035 (H4): un fragmento que ya no existe (versión nueva con la aplicación abierta) se detecta aquí y en el router.
    { provide: ErrorHandler, useClass: ManejadorDeErrores },
    provideAppInitializer(() => {
      inject(ActualizacionServicio);
    }),
    provideRouter(routes),
    { provide: ENTORNO, useValue: entorno },
    // IT-032: la sección «Vehículo» de la unidad la conecta AUT desde fuera; apagada la bandera, no aparece.
    {
      provide: SECCIONES_DE_UNIDAD,
      multi: true,
      useFactory: () => seccionVehiculoDeUnidad(inject(ENTORNO)),
    },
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
    provideAppInitializer(() => inject(EquipoServicio).consultar()),
  ],
};
