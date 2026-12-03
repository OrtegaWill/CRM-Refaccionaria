/**
 * Arranque común de las pruebas (angular.json: setupFiles). Ninguna prueba hereda lo que otra dejó en el
 * navegador (identidad de pestaña `pestana.*`, borradores, tokens): se limpia antes y después de cada una.
 */
function limpiar(): void {
  try {
    localStorage.clear();
    sessionStorage.clear();
  } catch {
    // Sin almacenamiento disponible no hay nada que limpiar.
  }
}

beforeEach(limpiar);
afterEach(limpiar);
