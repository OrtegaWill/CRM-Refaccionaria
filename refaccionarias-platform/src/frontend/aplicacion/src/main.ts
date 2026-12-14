import { isDevMode } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { App } from './app/app';
import { appConfig } from './app/app.config';
import { configuracionDeArranque } from './app/banderas-instalacion';
import { entorno } from './app/entorno';

// <registrar-trabajador> (IT-615; SPEC-SYN-005 T-01). Lo prueba herramientas/trabajador-de-servicio.prueba.mjs.
/**
 * Registra `sw.js` fuera de modo desarrollo, cuando la página ya cargó. Nunca lanza ni detiene el arranque:
 * sin HTTPS confiable o `localhost` el navegador lo rechaza y la aplicación sigue igual, sin abrir sin servidor.
 */
function registrarTrabajador(ventana: Window | undefined, desarrollo: boolean): void {
  try {
    if (desarrollo || !ventana || !('serviceWorker' in ventana.navigator)) return;
    const registrar = (): void => {
      try {
        ventana.navigator.serviceWorker
          .register('sw.js', { scope: './' })
          .catch((error: unknown) =>
            console.warn('No se registró el trabajador de servicio.', error),
          );
      } catch (error) {
        console.warn('No se registró el trabajador de servicio.', error);
      }
    };
    if (ventana.document.readyState === 'complete') registrar();
    else ventana.addEventListener('load', registrar, { once: true });
  } catch (error) {
    console.warn('No se registró el trabajador de servicio.', error);
  }
}
// </registrar-trabajador>

configuracionDeArranque(appConfig, entorno)
  .then((config) => bootstrapApplication(App, config))
  .catch((err) => console.error(err));
registrarTrabajador(globalThis.window, isDevMode());
