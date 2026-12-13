import { bootstrapApplication } from '@angular/platform-browser';
import { App } from './app/app';
import { appConfig } from './app/app.config';
import { configuracionDeArranque } from './app/banderas-instalacion';
import { entorno } from './app/entorno';

configuracionDeArranque(appConfig, entorno)
  .then((config) => bootstrapApplication(App, config))
  .catch((err) => console.error(err));
