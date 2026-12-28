// RECORRIDO «MANUAL» (IT-1150): las capturas del manual de usuario. Se pide solo: no usa la siembra de los demás recorridos sino
// la verosímil de `sembrar-manual.mjs`. Descubre solo los capítulos: `manual-<m>.mjs` (opcional: `preparar(c, s)` y
// `comprobar(todo)`) y `navegador/manual-<m>.mjs` (`recorrer`). Con `--capitulo=<m>[,<m>]` corre esos; sin él, todos.
//
//   node herramientas/recorrido/recorrido.mjs manual --capitulo=venta,caja --capturas <carpeta>
import { readdirSync } from 'node:fs';
import { rutaDe } from '../rutas.mjs';
import { palabraProhibida } from '../manual/comprobar-manual.mjs';
import { comprueba, igual, sql, todo } from './comun.mjs';
import { NEGOCIO, sembrarManual } from './sembrar-manual.mjs';

const NAVEGADOR = rutaDe('navegador', import.meta.url);

/** Los capítulos que tienen guion de navegador. */
export const descubrirCapitulos = (carpeta = NAVEGADOR) =>
  readdirSync(carpeta)
    .map((f) => /^manual-([a-z0-9-]+)\.mjs$/.exec(f)?.[1])
    .filter(Boolean)
    .sort();

/** Los capítulos de `--capitulo=a,b` (o `--capitulo a,b`); sin la opción, todos. Uno que no existe es un error. */
export function capitulosPedidos(args, disponibles) {
  const i = args.findIndex((a) => a === '--capitulo' || a.startsWith('--capitulo='));
  if (i < 0) return disponibles;
  const valor = args[i].includes('=') ? args[i].split('=')[1] : args[i + 1];
  const pedidos = (valor ?? '').split(',').filter(Boolean);
  const faltan = pedidos.filter((m) => !disponibles.includes(m));
  if (!pedidos.length || faltan.length)
    throw new Error(
      `Capítulo desconocido: ${faltan.join(', ') || '(ninguno)'} | los hay: ${disponibles.join(', ')}`,
    );
  return pedidos;
}

const delCapitulo = (m) =>
  readdirSync(rutaDe('.', import.meta.url)).includes(`manual-${m}.mjs`)
    ? import(`./manual-${m}.mjs`)
    : {};

let capitulos = [];

export async function preparar(c, s, { estado }) {
  capitulos = capitulosPedidos(process.argv.slice(2), descubrirCapitulos());
  Object.assign(s, await sembrarManual(c, { contrasenaTemporal: estado.contrasenaTemporal }));
  // La organización no se edita por la API y la instalación del recorrido le pone otro nombre: se cambia en su base desechable.
  sql(`UPDATE core_organizacion SET nombre = '${NEGOCIO.organizacion}'`);
  let extra = {};
  for (const m of capitulos)
    extra = { ...extra, ...(await (await delCapitulo(m)).preparar?.(c, s)) };
  return { ...extra, capitulos };
}

export async function comprobar(todos) {
  const { v } = todos;
  const capturas = v.datos.capturas ?? [];
  comprueba('manual: hay capturas', capturas.length > 0);
  for (const { nombre, texto } of capturas)
    igual(`manual: sin palabras prohibidas en ${nombre}`, palabraProhibida(texto), null);
  for (const [que, lista] of [
    ['errores de consola', v.consola],
    ['respuestas 5xx', v.http5xx],
    ['desbordes o botones tapados', [...v.desbordes, ...v.tapados]],
  ])
    comprueba(`manual: sin ${que}`, lista.length === 0, todo(lista));
  for (const m of capitulos) await (await delCapitulo(m)).comprobar?.(todos);
}
