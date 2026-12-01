// Rutas de archivo portables (IT-019, NFR-COM-02): "new URL(...).pathname" devuelve "/C:/..." en
// Windows y rompe fs y child_process; "fileURLToPath" da la ruta nativa en ambos sistemas.
import { fileURLToPath } from 'node:url';

/** Ruta nativa del sistema (con separadores propios) de una URL relativa a un módulo. */
export function rutaDe(relativa, base) {
  return fileURLToPath(new URL(relativa, base));
}

/** Ruta con "/" como separador, igual en Windows y Linux (para comparar y mostrar). */
export function conBarras(ruta) {
  return ruta.replaceAll('\\', '/');
}
