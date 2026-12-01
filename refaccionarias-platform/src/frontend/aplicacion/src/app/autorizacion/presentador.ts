import { Injector } from '@angular/core';
import type {
  PresentadorDeAutorizacion,
  SolicitudDeAutorizacion,
} from '@nucleo/autorizacion/autorizacion.tipos';

/**
 * El presentador del diálogo de autorización que registra `app.config.ts` (IT-020). Este archivo va en
 * el paquete inicial y por eso solo trae importaciones de tipos: el diálogo, la superposición y el
 * resto se cargan en el momento del primer 428 (`presentador.carga`).
 */
export function crearPresentador(injector: Injector): PresentadorDeAutorizacion {
  return {
    abrirDialogo: async (solicitud: SolicitudDeAutorizacion) =>
      (await import('./presentador.carga')).abrirDialogoDeAutorizacion(injector, solicitud),
    ofrecerVolverAPedir: async () =>
      (await import('./presentador.carga')).ofrecerVolverAPedir(injector),
  };
}
