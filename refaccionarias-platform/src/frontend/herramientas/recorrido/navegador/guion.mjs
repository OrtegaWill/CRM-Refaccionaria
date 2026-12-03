// Guion del navegador (IT-049, IT-052). Corre DENTRO del contenedor de Playwright, con la aplicación compilada y el servidor real.
// Opera como lo haría la gente (clics, teclado y atajos) y NUNCA recarga la página: `page.goto` perdería la sesión. Recorre
// el que diga `siembra.recorrido` y escribe `/pw/resultado-<recorrido>.json` con lo que vio en pantalla; las comprobaciones
// contra el cálculo propio, la API y la base las hace el orquestador (`recorrido.mjs`). Las capturas van a `/fotos/claro` y `/fotos/oscuro`.
import { writeFileSync } from 'node:fs';
import { lanzar, observado, siembra } from './lib.mjs';

const navegador = await lanzar();
try {
  const { recorrer } = await import(`./${siembra.recorrido}.mjs`);
  await recorrer({ navegador, siembra });
} finally {
  writeFileSync(`/pw/resultado-${siembra.recorrido}.json`, JSON.stringify(observado, null, 1));
  await navegador.close();
}
