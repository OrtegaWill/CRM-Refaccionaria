// Política de vulnerabilidades de producción (IT-009, P4; M-7 de IT-002).
// Lee la salida de `npm audit --json --omit=dev` y auditoria-excepciones.json. Falla si hay un aviso
// alto o crítico sin excepción vigente, si una excepción está vencida o mal formada, o si la salida
// no se puede interpretar (sin red, error del registro).
// Uso: node herramientas/auditoria.mjs <salida-audit.json> [auditoria-excepciones.json]
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { rutaDe } from './rutas.mjs';

const GRAVES = new Set(['high', 'critical']);
const FECHA = /^\d{4}-\d{2}-\d{2}$/;

/** Avisos altos o críticos de la salida de npm audit (formato 2): [{id, paquete, severidad, titulo}] */
export function avisosGraves(salida) {
  if (!salida || typeof salida !== 'object' || salida.error)
    throw new Error(
      `salida de npm audit inválida${salida?.error ? `: ${salida.error.summary ?? salida.error.code}` : ''}`,
    );
  if (salida.auditReportVersion !== 2 || typeof salida.vulnerabilities !== 'object')
    throw new Error(
      'salida de npm audit en un formato desconocido (se esperaba auditReportVersion 2)',
    );
  const avisos = new Map();
  for (const [paquete, v] of Object.entries(salida.vulnerabilities)) {
    if (!GRAVES.has(v.severity)) continue;
    const directos = (v.via ?? []).filter((x) => typeof x === 'object' && GRAVES.has(x.severity));
    if (directos.length === 0) {
      // Grave solo por una dependencia: el aviso se reporta en el paquete que lo origina.
      continue;
    }
    for (const x of directos) {
      const id = (x.url ?? '').split('/').pop() || String(x.source ?? paquete);
      if (!avisos.has(id))
        avisos.set(id, {
          id,
          paquete: x.name ?? paquete,
          severidad: x.severity,
          titulo: x.title ?? '',
        });
    }
  }
  return [...avisos.values()];
}

/**
 * Fecha AAAA-MM-DD en hora universal (UTC), la misma en Windows y Linux y sin importar la zona
 * horaria del ejecutor (IT-019): la caducidad de una excepción no depende de dónde corre la CI.
 */
export function hoyUtc(ahora = new Date()) {
  return ahora.toISOString().slice(0, 10);
}

/** Problemas de la lista de excepciones: campos vacíos, fecha inválida, duplicados. */
export function problemasDeExcepciones(archivo) {
  const lista = archivo?.excepciones;
  if (!Array.isArray(lista)) return ['el archivo de excepciones no tiene la lista "excepciones"'];
  const problemas = [];
  const vistos = new Set();
  lista.forEach((e, i) => {
    const donde = `excepción ${i + 1} (${e?.aviso ?? 'sin aviso'})`;
    for (const campo of ['aviso', 'motivo', 'caduca', 'responsable'])
      if (typeof e?.[campo] !== 'string' || e[campo].trim() === '')
        problemas.push(`${donde}: falta "${campo}"`);
    if (typeof e?.caduca === 'string' && e.caduca !== '' && !FECHA.test(e.caduca))
      problemas.push(`${donde}: "caduca" debe ser AAAA-MM-DD`);
    if (vistos.has(e?.aviso)) problemas.push(`${donde}: aviso repetido`);
    vistos.add(e?.aviso);
  });
  return problemas;
}

/**
 * @param salida resultado de npm audit --json
 * @param archivo contenido de auditoria-excepciones.json
 * @param hoy fecha AAAA-MM-DD (UTC) contra la que se mide la caducidad
 * @returns {string[]} problemas; vacío si la política se cumple
 */
export function evaluar(salida, archivo, hoy) {
  const problemas = problemasDeExcepciones(archivo);
  const lista = Array.isArray(archivo?.excepciones) ? archivo.excepciones : [];
  const vigentes = new Set();
  for (const e of lista) {
    if (FECHA.test(e?.caduca ?? '') && e.caduca < hoy)
      problemas.push(
        `excepción de ${e.aviso} vencida el ${e.caduca}: renovarla con motivo o quitarla`,
      );
    else if (e?.aviso) vigentes.add(e.aviso);
  }
  for (const a of avisosGraves(salida))
    if (!vigentes.has(a.id))
      problemas.push(
        `${a.severidad} sin excepción vigente: ${a.id} en ${a.paquete}${a.titulo ? ` (${a.titulo})` : ''}`,
      );
  return problemas;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const rutaSalida = process.argv[2];
  const rutaExc =
    process.argv[3] ?? rutaDe('../auditoria-excepciones.json', import.meta.url);
  if (!rutaSalida) {
    console.error('Uso: node herramientas/auditoria.mjs <salida-audit.json> [excepciones.json]');
    process.exit(2);
  }
  let problemas;
  try {
    const salida = JSON.parse(readFileSync(rutaSalida, 'utf8'));
    const archivo = JSON.parse(readFileSync(rutaExc, 'utf8'));
    problemas = evaluar(salida, archivo, hoyUtc());
  } catch (e) {
    problemas = [`no se pudo evaluar la auditoría: ${e.message}`];
  }
  if (problemas.length > 0) {
    for (const p of problemas) console.error(`::error::${p}`);
    process.exit(1);
  }
  console.log(
    'Auditoría de producción: sin vulnerabilidades altas o críticas sin excepción vigente.',
  );
}
