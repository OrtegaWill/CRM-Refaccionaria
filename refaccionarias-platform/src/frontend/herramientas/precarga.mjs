// Lista de precarga del trabajador de servicio (IT-615; SPEC-SYN-005 §11 paso 1 y T-01).
// Corre al final de `npm run build`. Escribe `precarga.json` con todos los archivos de la salida, también los
// fragmentos de carga diferida, y la huella del contenido; luego pone esa huella en `sw.js`, para que cada
// compilación distinta sea una versión nueva del trabajador.
// Uso: node herramientas/precarga.mjs [carpeta]   (por omisión dist/aplicacion/browser)
import { createHash } from 'node:crypto';
import { existsSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { conBarras, rutaDe } from './rutas.mjs';

/** Marca de `aplicacion/public/sw.js` que se sustituye por la huella. */
export const MARCA_DE_HUELLA = '__HUELLA_DE_PRECARGA__';

/**
 * Lo que no se precarga: el propio trabajador y su lista; `banderas.json`, que es de la instalación y sin
 * servidor valen las compiladas (D4); y los mapas de fuente.
 */
const FUERA = new Set(['sw.js', 'precarga.json', 'banderas.json']);
const esFuera = (ruta) => FUERA.has(ruta) || ruta.endsWith('.map');

function recorrer(dir) {
  const lista = [];
  for (const n of readdirSync(dir)) {
    const ruta = join(dir, n);
    if (statSync(ruta).isDirectory()) lista.push(...recorrer(ruta));
    else lista.push(ruta);
  }
  return lista;
}

/** @returns {{ huella: string, archivos: string[] }} rutas relativas con "/", en orden. */
export function calcularPrecarga(carpeta) {
  const archivos = recorrer(carpeta)
    .map((r) => conBarras(relative(carpeta, r)))
    .filter((r) => !esFuera(r))
    .sort();
  if (!archivos.includes('index.html')) throw new Error(`No hay index.html en ${carpeta}.`);
  const resumen = createHash('sha256');
  // El trabajador sin sellar también cuenta: si solo cambia su lógica, la caché es otra.
  const sw = join(carpeta, 'sw.js');
  if (existsSync(sw)) resumen.update(readFileSync(sw)).update('\0');
  for (const a of archivos) {
    resumen.update(a).update('\0');
    resumen
      .update(
        createHash('sha256')
          .update(readFileSync(join(carpeta, a)))
          .digest(),
      )
      .update('\0');
  }
  return { huella: resumen.digest('hex').slice(0, 20), archivos };
}

/** Escribe precarga.json y sella sw.js con la huella. */
export function generarPrecarga(carpeta) {
  const precarga = calcularPrecarga(carpeta);
  writeFileSync(join(carpeta, 'precarga.json'), JSON.stringify(precarga, null, 2) + '\n');
  const sw = join(carpeta, 'sw.js');
  if (!existsSync(sw)) throw new Error(`No hay sw.js en ${carpeta}.`);
  const texto = readFileSync(sw, 'utf8');
  if (!texto.includes(MARCA_DE_HUELLA))
    throw new Error(`${sw} no tiene la marca ${MARCA_DE_HUELLA} (¿ya estaba sellado?).`);
  writeFileSync(sw, texto.replaceAll(MARCA_DE_HUELLA, precarga.huella));
  return precarga;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const carpeta = process.argv[2] ?? rutaDe('../dist/aplicacion/browser', import.meta.url);
  try {
    const { huella, archivos } = generarPrecarga(carpeta);
    console.log(`Precarga: ${archivos.length} archivos, huella ${huella}.`);
  } catch (error) {
    console.error(`::error::${error.message}`);
    process.exit(1);
  }
}
