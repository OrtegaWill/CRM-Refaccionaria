// Prueba de licencias de los paquetes npm (IT-002, T6, P6; política de licencias DEC-062).
// Lee package-lock.json y falla con cualquier paquete GPL, AGPL o LGPL, o sin licencia declarada,
// sea de producción o de desarrollo. Uso: node herramientas/licencias.mjs [ruta/package-lock.json]
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { rutaDe } from './rutas.mjs';

const PROHIBIDA = /(?:^|[^A-Za-z])(?:A|L)?GPL/i;
const SIN_LICENCIA = /^(?:UNLICENSED|UNKNOWN|SEE LICENSE IN.*|)$/i;

/**
 * Evalúa una expresión SPDX sencilla. `A OR B` se acepta si alguna alternativa es aceptable (se
 * puede usar el paquete con la licencia permitida); `A AND B` exige que todas lo sean.
 */
export function esAceptable(expresion) {
  const e = (expresion ?? '').trim();
  if (SIN_LICENCIA.test(e)) return false;
  const sinParentesis = e.replace(/^\((.*)\)$/, '$1');
  if (/\sOR\s/i.test(sinParentesis)) return sinParentesis.split(/\sOR\s/i).some(esAceptable);
  if (/\sAND\s/i.test(sinParentesis)) return sinParentesis.split(/\sAND\s/i).every(esAceptable);
  return !PROHIBIDA.test(sinParentesis);
}

/** @returns {{paquete:string, licencia:string, motivo:string}[]} paquetes que incumplen */
export function analizar(lock) {
  const fallas = [];
  for (const [ruta, datos] of Object.entries(lock.packages ?? {})) {
    if (ruta === '' || datos.link) continue; // la raíz y los enlaces no son paquetes de terceros
    const licencia = datos.license ?? '';
    const nombre =
      ruta.replace(/^.*node_modules\//, '') + (datos.version ? `@${datos.version}` : '');
    if (!licencia)
      fallas.push({
        paquete: nombre,
        licencia: '(sin declarar)',
        motivo: 'sin licencia declarada',
      });
    else if (!esAceptable(licencia))
      fallas.push({
        paquete: nombre,
        licencia,
        motivo: 'licencia no permitida (GPL, AGPL, LGPL o sin licencia)',
      });
  }
  return fallas;
}

/** Resumen de licencias por cantidad de paquetes, para el reporte. */
export function resumen(lock) {
  const cuenta = {};
  for (const [ruta, datos] of Object.entries(lock.packages ?? {})) {
    if (ruta === '' || datos.link) continue;
    const l = datos.license ?? '(sin declarar)';
    cuenta[l] = (cuenta[l] ?? 0) + 1;
  }
  return cuenta;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const ruta = process.argv[2] ?? rutaDe('../package-lock.json', import.meta.url);
  const lock = JSON.parse(readFileSync(ruta, 'utf8'));
  const fallas = analizar(lock);
  console.log(`Paquetes revisados: ${Object.keys(lock.packages ?? {}).length - 1}`);
  console.log('Licencias:', JSON.stringify(resumen(lock)));
  if (fallas.length > 0) {
    for (const f of fallas) console.error(`::error::${f.paquete} — ${f.licencia}: ${f.motivo}`);
    process.exit(1);
  }
  console.log('Ningún paquete tiene licencia GPL, AGPL o LGPL ni sin declarar.');
}
