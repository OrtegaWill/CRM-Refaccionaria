import { defineConfig } from 'vitest/config';

// Pruebas de las herramientas del repositorio (contraste, licencias, frontera, valores sueltos).
// Corren en Node, sin navegador ni Angular.
export default defineConfig({
  test: {
    environment: 'node',
    include: ['herramientas/**/*.prueba.mjs'],
    root: new URL('..', import.meta.url).pathname,
  },
});
