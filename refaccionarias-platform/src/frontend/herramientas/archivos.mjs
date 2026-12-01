import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { conBarras, rutaDe } from './rutas.mjs';

export const RAIZ = rutaDe('..', import.meta.url);

/** Archivos del código propio (no pruebas) bajo las carpetas dadas, con su texto. */
export function archivosDe(carpetas, extensiones, { incluirPruebas = false } = {}) {
  const salida = [];
  const recorrer = (dir) => {
    for (const nombre of readdirSync(dir)) {
      if (nombre === 'node_modules' || nombre === 'dist' || nombre === '.angular') continue;
      const ruta = join(dir, nombre);
      if (statSync(ruta).isDirectory()) {
        recorrer(ruta);
      } else if (extensiones.some((e) => nombre.endsWith(e))) {
        if (!incluirPruebas && /\.spec\.ts$/.test(nombre)) continue;
        salida.push({ ruta: conBarras(relative(RAIZ, ruta)), texto: readFileSync(ruta, 'utf8') });
      }
    }
  };
  for (const carpeta of carpetas) recorrer(join(RAIZ, carpeta));
  return salida;
}
