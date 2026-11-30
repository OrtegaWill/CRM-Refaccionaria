import axe from 'axe-core';

/**
 * Auxiliar de pruebas (no se distribuye con la aplicación): corre axe-core sobre un elemento.
 * jsdom no calcula el contraste real ni la distribución, por eso 'color-contrast' va apagada;
 * el contraste se prueba aparte, sobre tokens.css (herramientas/contraste.prueba.mjs).
 */
export async function violacionesAxe(elemento: Element): Promise<string[]> {
  const resultado = await axe.run(elemento, {
    rules: { 'color-contrast': { enabled: false }, region: { enabled: false } },
  });
  return resultado.violations.map((v) => `${v.id}: ${v.help}`);
}
