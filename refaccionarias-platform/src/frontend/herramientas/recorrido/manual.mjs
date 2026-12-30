// RECORRIDO «MANUAL» (IT-1150, parte B): capturas del manual de usuario de la sucursal, capítulo por capítulo. Se pide solo:
//
//   node herramientas/recorrido/recorrido.mjs manual [--capitulo <m>[,<m>]] --capturas <carpeta>
//
// Levanta el entorno como los demás (MySQL, servidor y copia de la aplicación), pero en lugar de `sembrar.mjs` (cuyos textos
// «de prueba» saldrían en pantalla) siembra con `sembrar-manual.mjs`. Los capítulos se DESCUBREN solos: cada uno son dos
// archivos con el mismo nombre, `manual-<m>.mjs` (aquí; `preparar` y `comprobar`, ambos opcionales) y
// `navegador/manual-<m>.mjs` (el guion, con `recorrer`); nadie edita este archivo ni `recorrido.mjs` para agregar uno.
// Sin `--capitulo` corre todos los descubiertos, en orden alfabético. Las capturas quedan en
// `<capturas>/manual-usuario/<carpeta>/imagenes/` (PNG y su `.txt`), la misma forma que `refaccionarias-platform/docs/manual-usuario`.
//
// Contrato de un capítulo:
//   preparar(c, s, { carpetaNavegador, estado, capitulo }) → lo propio del capítulo (va a su guion junto con la siembra común);
//   comprobar({ c, s, v, extra, estado, capitulo })        → `v.datos` es lo que su guion anotó en `datos`;
//   navegador: recorrer({ navegador, siembra, capitulo, datos }) y `capturaManual` de `navegador/captura-manual.mjs`.
// Aquí se comprueba lo común a todos: que cada capítulo llegó al final, que tomó capturas, que cada PNG mide lo de su perfil y
// trae su `.txt`, y que ningún texto visible lleva palabras prohibidas ni correos.
import { existsSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { rutaDe } from '../rutas.mjs';
import { comprueba, igual, limpieza, todo } from './comun.mjs';
import { PERFILES } from './navegador/captura-manual.mjs';
import { PARECE_CORREO, sembrarManual } from './sembrar-manual.mjs';

const AQUI = rutaDe('.', import.meta.url);
const NOMBRE_DE_CAPITULO = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
const ARCHIVO_DE_CAPITULO = /^manual-([a-z0-9]+(?:-[a-z0-9]+)*)\.mjs$/;

/**
 * Los capítulos que hay: `manual-<m>.mjs` junto a este archivo con su `navegador/manual-<m>.mjs`. Las pruebas
 * (`*.prueba.mjs`) no cuentan. Un capítulo con solo una de las dos mitades es un error (se dice cuál falta).
 */
export function descubrirCapitulos(dir = AQUI) {
  const nombres = (d) =>
    existsSync(d)
      ? readdirSync(d)
          .map((n) => ARCHIVO_DE_CAPITULO.exec(n)?.[1])
          .filter(Boolean)
      : [];
  const servidor = new Set(nombres(dir));
  const guion = new Set(nombres(join(dir, 'navegador')));
  const solos = [
    ...[...servidor].filter((m) => !guion.has(m)).map((m) => `navegador/manual-${m}.mjs`),
    ...[...guion].filter((m) => !servidor.has(m)).map((m) => `manual-${m}.mjs`),
  ];
  if (solos.length) throw new Error('Capítulo del manual incompleto; falta: ' + solos.join(', '));
  return [...servidor].sort();
}

/** Los capítulos que se piden con `--capitulo a,b` (sin la opción: todos). Un nombre que no existe es un error. */
export function capitulosPedidos(argv, disponibles) {
  const i = argv.indexOf('--capitulo');
  if (i === -1) return [...disponibles];
  const valor = argv[i + 1];
  if (!valor || valor.startsWith('--')) throw new Error('--capitulo pide uno o más nombres: a,b');
  const pedidos = [...new Set(valor.split(',').map((x) => x.trim()))];
  const malos = pedidos.filter((m) => !NOMBRE_DE_CAPITULO.test(m) || !disponibles.includes(m));
  if (malos.length)
    throw new Error(
      `Capítulo del manual desconocido: ${malos.join(', ')} | los hay: ${disponibles.join(', ') || 'ninguno'}`,
    );
  return pedidos;
}

/** Nombre neutro de la organización (Administración > Empresa) con que nace la instalación del manual (DEC-345). */
export const ORGANIZACION = 'Refaccionaria Sucursal Centro';

/** Lo que `recorrido.mjs` pasa a `levantar` para este recorrido: solo el nombre de la organización. */
export const entorno = () => ({ organizacion: ORGANIZACION });

// ——— Guarda del entorno desechable ———

/** El prefijo de la terminal de desarrollo que `entorno-real.mjs` da a cada corrida (`nuevoTokenDeTerminal`; la prueba lo fija). */
export const PREFIJO_TERMINAL_DEL_RECORRIDO = 'terminal-recorrido-';

/**
 * Por qué `estado` NO es el entorno desechable de `recorrido.mjs` (lista vacía: sí lo es). Lo que ese entorno siempre tiene:
 * la API en 127.0.0.1 (`levantar`), la terminal de desarrollo con su prefijo (`nuevoTokenDeTerminal`) y su carpeta temporal.
 * Un central o una sucursal instalada no cumplen las dos primeras.
 */
export function entornoDesechable(estado) {
  const motivos = [];
  let host = null;
  try {
    host = new URL(String(estado?.api ?? '')).hostname;
  } catch {
    /* sin dirección */
  }
  if (host !== '127.0.0.1')
    motivos.push(`la API no es la local del recorrido (${host ?? 'sin dirección'})`);
  if (!String(estado?.tokenTerminal ?? '').startsWith(PREFIJO_TERMINAL_DEL_RECORRIDO))
    motivos.push('la terminal no es la de desarrollo del recorrido');
  if (!estado?.carpeta) motivos.push('no tiene la carpeta temporal del recorrido');
  return motivos;
}

/**
 * Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). `sembrarManual` no es idempotente y
 * no se niega a un central: por eso `preparar` lo exige antes de sembrar, y cada capítulo puede exigirlo otra vez.
 */
export function exigirEntornoDesechable(estado, quien = 'Manual') {
  const motivos = entornoDesechable(estado);
  if (motivos.length)
    throw new Error(
      `${quien}: se niega a sembrar fuera del entorno desechable de recorrido.mjs: ` +
        motivos.join('; '),
    );
}

/** Carga la mitad del servidor de un capítulo (se reemplaza en las pruebas). */
export const cargarCapitulo = (m) => import(`./manual-${m}.mjs`);

/**
 * Siembra común y la de cada capítulo pedido. `s` es el objeto del orquestador: llega vacío (no se corrió `sembrar.mjs`) y se
 * llena aquí, para que el orquestador renueve la sesión del administrador y pase `cajero` y `supervisor` al guion.
 */
export async function preparar(
  c,
  s,
  {
    carpetaNavegador,
    estado,
    argv = process.argv.slice(2),
    cargar = cargarCapitulo,
    sembrar = sembrarManual,
  } = {},
) {
  // Antes de cualquier llamada: solo en el entorno desechable de `recorrido.mjs` (ni un central ni una sucursal instalada).
  exigirEntornoDesechable(estado);
  const capitulos = capitulosPedidos(argv, descubrirCapitulos());
  Object.assign(s, await sembrar(c, { contrasenaTemporal: estado.contrasenaTemporal }));
  const porCapitulo = {};
  const fallidos = {};
  for (const m of capitulos) {
    try {
      const modulo = await cargar(m);
      porCapitulo[m] =
        (await modulo.preparar?.(c, s, { carpetaNavegador, estado, capitulo: m })) ?? {};
    } catch (e) {
      // El capítulo no se recorre, pero los demás sí (una sola corrida en GitHub da todas las capturas).
      fallidos[m] = String(e?.message ?? e).slice(0, 600);
    }
  }
  const recorrer = capitulos.filter((m) => !(m in fallidos));
  return {
    capitulos: recorrer,
    pedidos: capitulos,
    fallidos,
    porCapitulo,
    usuarios: s.usuarios,
    negocio: s.negocio,
    avisosDeSiembra: s.avisos ?? [],
  };
}

/** Lo que no debe verse en el texto de una captura: palabras prohibidas y correos. */
export function problemasDelTexto(texto) {
  const prohibidas = buscarPalabrasProhibidas(texto ?? '');
  const correo = PARECE_CORREO.exec(texto ?? '')?.[0] ?? null;
  return { prohibidas, correo };
}

/** Comprobaciones comunes a toda captura del manual (las del capítulo van en su `comprobar`). */
export function comprobarCapturas(m, capturas) {
  comprueba(`Manual ${m}: tomó capturas`, capturas.length > 0, todo(capturas.length));
  const repetidas = capturas
    .map((x) => `${x.carpeta}/${x.nombre}`)
    .filter((n, i, todas) => todas.indexOf(n) !== i);
  comprueba(`Manual ${m}: ninguna captura repetida`, repetidas.length === 0, todo(repetidas));
  for (const x of capturas) {
    const quien = `Manual ${m} · ${x.carpeta}/${x.nombre}`;
    const medida = PERFILES[x.perfil];
    comprueba(
      `${quien}: mide ${medida?.width}×${medida?.height} (${x.perfil})`,
      Boolean(medida) && x.ancho === medida.width && x.alto === medida.height,
      `${x.ancho}×${x.alto}`,
    );
    comprueba(`${quien}: la imagen no está vacía`, x.bytes > 0, todo(x.bytes));
    comprueba(
      `${quien}: trae su texto visible`,
      typeof x.texto === 'string' && x.texto.trim() !== '',
    );
    const { prohibidas, correo } = problemasDelTexto(x.texto);
    comprueba(
      `${quien}: sin palabras prohibidas en pantalla`,
      prohibidas.length === 0,
      todo(prohibidas),
    );
    comprueba(`${quien}: sin correos en pantalla`, correo === null, String(correo));
  }
}

export async function comprobar({ c, s, v, extra, estado, cargar = cargarCapitulo }) {
  const capitulos = v.datos?.capitulos ?? {};
  igual('Manual: avisos de la siembra', todo(extra.avisosDeSiembra), todo([]));
  for (const [m, error] of Object.entries(extra.fallidos ?? {}))
    comprueba(`Manual ${m}: la preparación del capítulo llegó al final`, false, error);
  for (const m of extra.capitulos) {
    const propio = capitulos[m];
    comprueba(
      `Manual ${m}: el guion del capítulo llegó al final`,
      propio && !propio.error,
      propio?.error ?? 'sin resultado',
    );
    comprobarCapturas(m, propio?.capturas ?? []);
    try {
      const modulo = await cargar(m);
      await modulo.comprobar?.({
        c,
        s,
        v: { ...v, datos: { ...(propio?.datos ?? {}), capturas: propio?.capturas ?? [] } },
        extra: extra.porCapitulo?.[m] ?? {},
        estado,
        capitulo: m,
      });
    } catch (e) {
      comprueba(
        `Manual ${m}: las comprobaciones del capítulo llegaron al final`,
        false,
        String(e?.message ?? e),
      );
    }
  }
  limpieza(v, 'Manual');
}
