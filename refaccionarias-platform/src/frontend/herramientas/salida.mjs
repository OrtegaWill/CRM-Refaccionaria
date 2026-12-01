// Revisión de la salida de compilación de producción (IT-002, criterios 8 y 11).
// Uso: node herramientas/salida.mjs [carpeta]   (por omisión dist/aplicacion/browser)
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { rutaDe } from './rutas.mjs';

/** Marcas que solo existen en la página de muestra del Design System. */
export const MARCAS_DE_MUESTRA = ['Muestra del Design System', 'app-muestra'];

/**
 * Marcas del entorno de desarrollo (IT-012, criterio 9): el token de terminal ficticio de
 * entorno.desarrollo.ts y el nombre de ese archivo. Si aparecen en la salida, la compilación de
 * producción se llevó la configuración de desarrollo.
 */
export const MARCAS_DE_DESARROLLO = [
  'token-ficticio-de-terminal-de-desarrollo',
  'entorno.desarrollo',
];

const DOMINIOS_DE_FUENTES =
  /fonts\.googleapis\.com|fonts\.gstatic\.com|use\.typekit\.net|fonts\.bunny\.net|cdn\.jsdelivr\.net|unpkg\.com|cdnjs\.cloudflare\.com/;

function archivos(dir) {
  const lista = [];
  for (const n of readdirSync(dir)) {
    const ruta = join(dir, n);
    if (statSync(ruta).isDirectory()) lista.push(...archivos(ruta));
    else lista.push(ruta);
  }
  return lista;
}

/** @returns {string[]} problemas encontrados */
export function revisarSalida(carpeta) {
  if (!existsSync(carpeta)) return [`No existe la carpeta de salida ${carpeta}; falta compilar.`];
  const problemas = [];
  const todos = archivos(carpeta);
  const texto = todos.filter((r) => /\.(?:js|css|html|json|webmanifest|svg)$/.test(r));
  for (const ruta of texto) {
    const contenido = readFileSync(ruta, 'utf8');
    const ext = contenido.match(DOMINIOS_DE_FUENTES);
    if (ext) problemas.push(`${ruta}: referencia al dominio externo ${ext[0]}`);
    if (/\.(?:css|html)$/.test(ruta)) {
      for (const m of contenido.matchAll(
        /(?:url\(\s*["']?|src=["']|href=["'])(https?:)?\/\/[^"')\s]+/g,
      )) {
        problemas.push(`${ruta}: carga un recurso externo (${m[0]})`);
      }
    }
    for (const marca of MARCAS_DE_DESARROLLO) {
      if (contenido.includes(marca))
        problemas.push(`${ruta}: contiene la configuración de desarrollo («${marca}»)`);
    }
    for (const marca of MARCAS_DE_MUESTRA) {
      if (contenido.includes(marca))
        problemas.push(`${ruta}: contiene la página de muestra («${marca}»)`);
    }
  }
  const fuentes = todos.filter((r) => r.endsWith('.woff2'));
  if (fuentes.length < 2)
    problemas.push('Faltan las fuentes incluidas (Inter y JetBrains Mono en .woff2).');
  return problemas;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const carpeta =
    process.argv[2] ?? rutaDe('../dist/aplicacion/browser', import.meta.url);
  const problemas = revisarSalida(carpeta);
  if (problemas.length > 0) {
    for (const p of problemas) console.error(`::error::${p}`);
    process.exit(1);
  }
  console.log(
    'Salida de producción: fuentes propias, sin dominios externos, sin la página de muestra y sin el token de terminal de desarrollo.',
  );
}
