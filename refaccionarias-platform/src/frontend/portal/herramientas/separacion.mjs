// Separación de la sucursal y el portal en la salida de producción (IT-635, mutación 2).
// Uso: node portal/herramientas/separacion.mjs   (después de compilar los dos proyectos)
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

/** Textos que solo existen en la biblioteca `portal` (encabezado de la marca y selector de su marco). */
export const MARCAS_DEL_PORTAL = ['X-Marca-Portal', 'app-portal-marco', 'portal.sesion.confirmar'];
/** Textos que solo existen en la sesión y el arranque de la sucursal. */
export const MARCAS_DE_LA_SUCURSAL = ['X-Correlacion', 'X-Dispositivo', 'sw.js'];

function textos(dir) {
  const lista = [];
  for (const n of readdirSync(dir)) {
    const ruta = join(dir, n);
    if (statSync(ruta).isDirectory()) lista.push(...textos(ruta));
    else if (/\.(?:js|html)$/.test(n)) lista.push(ruta);
  }
  return lista;
}

/** @returns {string[]} problemas: marcas del otro proyecto en cada salida. */
export function revisarSeparacion(aplicacion, portal) {
  const problemas = [];
  for (const [carpeta, ajenas, nombre] of [
    [aplicacion, MARCAS_DEL_PORTAL, 'aplicacion'],
    [portal, MARCAS_DE_LA_SUCURSAL, 'portal'],
  ]) {
    if (!existsSync(carpeta)) {
      problemas.push(`No existe ${carpeta}; falta compilar ${nombre}.`);
      continue;
    }
    for (const ruta of textos(carpeta)) {
      const contenido = readFileSync(ruta, 'utf8');
      for (const marca of ajenas)
        if (contenido.includes(marca)) problemas.push(`${nombre}: ${ruta} contiene «${marca}».`);
    }
  }
  return problemas;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const dist = fileURLToPath(new URL('../../dist/', import.meta.url));
  const problemas = revisarSeparacion(
    join(dist, 'aplicacion', 'browser'),
    join(dist, 'portal', 'browser'),
  );
  for (const p of problemas) console.error(p);
  if (problemas.length) process.exit(1);
  console.log('Separación correcta: ninguna salida contiene código del otro proyecto.');
}
