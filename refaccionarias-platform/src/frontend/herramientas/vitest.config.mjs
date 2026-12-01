import { defineConfig } from 'vitest/config';
import { rutaDe } from './rutas.mjs';

// Pruebas de las herramientas del repositorio (contraste, licencias, frontera, valores sueltos).
// Corren en Node, sin navegador ni Angular.
export default defineConfig({
  test: {
    environment: 'node',
    include: ['herramientas/**/*.prueba.mjs'],
    root: rutaDe('..', import.meta.url),
  },
});
