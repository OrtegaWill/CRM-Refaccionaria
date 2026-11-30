/** Texto de todas las hojas de estilo que Angular inyectó en el documento de prueba. */
export function textoDeEstilos(): string {
  return Array.from(document.querySelectorAll('style'))
    .map((s) => s.textContent ?? '')
    .join('\n');
}
