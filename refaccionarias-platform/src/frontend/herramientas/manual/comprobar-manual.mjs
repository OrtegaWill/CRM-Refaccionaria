// Comprueba el manual de usuario (IT-1150): palabras prohibidas, imágenes, rutas, enlaces, permisos, mensajes, secciones y lo
// excluido. Sale con código distinto de 0 y dice archivo y línea.
//
//   node herramientas/manual/comprobar-manual.mjs <carpeta> [--textos <dir>] [--borrador]
//
// `--textos` añade los `.txt` (texto visible de cada captura) de otra carpeta; los de `imagenes/` se revisan siempre.
// `--borrador`: una imagen citada que aún no existe es aviso, para redactar antes de capturar.
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { dirname, join, relative, resolve, sep } from 'node:path';
import { pathToFileURL } from 'node:url';
import ts from 'typescript';
import { rutaDe } from '../rutas.mjs';

const APP = rutaDe('../../aplicacion/src/app', import.meta.url);
const NUCLEO = rutaDe('../../bibliotecas/nucleo', import.meta.url);
const PERMISOS = rutaDe('../../../../docs/02-requirements/permisos.md', import.meta.url);

/** La única lista de palabras prohibidas. Se comparan sin mayúsculas ni acentos y por palabra completa (también en plural). */
export const PALABRAS_PROHIBIDAS = [
  'ejemplo',
  'demo',
  'demostración',
  'sandbox',
  'example',
  'ficticio',
  'lorem',
  'de prueba',
  'modo pruebas',
  'ambiente de pruebas',
];

export const normalizar = (t) => t.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();

const PATRONES = PALABRAS_PROHIBIDAS.map((palabra) => {
  let base = normalizar(palabra).replace(/ /g, '[\\s_-]+');
  if (base.endsWith('ficticio')) base = base.slice(0, -1) + '[oa]';
  return { palabra, patron: new RegExp(`(?<![a-z0-9])${base}(?:es|s)?(?![a-z0-9])`) };
});

/** La primera palabra prohibida del texto, o `null`. */
export const palabraProhibida = (texto) => {
  const t = normalizar(texto);
  return PATRONES.find((p) => p.patron.test(t))?.palabra ?? null;
};

export const SECCIONES_DE_CAPITULO = [
  'Para qué sirve',
  'Quién lo hace y qué permiso necesita',
  'Antes de empezar',
  'Pasos',
  'Si algo sale mal',
  'Relacionado',
];
export const COLUMNAS_DE_PANTALLA = [
  'Botón u opción',
  'Qué hace',
  'Cuándo se usa',
  'Permiso',
  'Si falla',
];
const EXCLUIDAS_DE_LA_SUCURSAL = [
  'existencia-red',
  'solicitudes-red',
  'traspasos-red',
  'recepcion-red',
  'cierre-red',
];
const DESPUES = ['/taller', '/autorizar-equipo'];
/** Las carpetas de los capítulos «después, al congelar pantallas»: solo ahí se citan Taller y teléfonos. */
const CARPETA_DESPUES = /(^|\/)[^/]*(taller|telefonos)[^/]*\//i;

// ---- rutas de la aplicación, leídas del código ----

const fuentes = new Map();
function fuente(archivo) {
  if (!fuentes.has(archivo))
    fuentes.set(
      archivo,
      ts.createSourceFile(archivo, readFileSync(archivo, 'utf8'), ts.ScriptTarget.Latest, true),
    );
  return fuentes.get(archivo);
}

/** El valor de `const <nombre>` del archivo, o de donde lo importe. */
function declaracion(nombre, archivo) {
  for (const s of fuente(archivo).statements) {
    if (ts.isVariableStatement(s))
      for (const d of s.declarationList.declarations)
        if (ts.isIdentifier(d.name) && d.name.text === nombre && d.initializer)
          return { nodo: d.initializer, archivo };
    if (ts.isImportDeclaration(s) && s.moduleSpecifier.text.startsWith('.')) {
      const elementos = s.importClause?.namedBindings?.elements ?? [];
      if (!elementos.some((e) => e.name.text === nombre)) continue;
      const destino = resolve(dirname(archivo), s.moduleSpecifier.text) + '.ts';
      return existsSync(destino) ? declaracion(nombre, destino) : null;
    }
  }
  return null;
}

/** Las rutas que describe una expresión: completas, con la de su padre delante. */
function rutasDe(nodo, archivo, padre) {
  const seguir = (n) => rutasDe(n, archivo, padre);
  if (
    ts.isAsExpression(nodo) ||
    ts.isSatisfiesExpression(nodo) ||
    ts.isParenthesizedExpression(nodo)
  )
    return seguir(nodo.expression);
  if (ts.isSpreadElement(nodo)) return seguir(nodo.expression);
  if (ts.isArrayLiteralExpression(nodo)) return nodo.elements.flatMap(seguir);
  if (ts.isIdentifier(nodo)) {
    const d = declaracion(nodo.text, archivo);
    return d ? rutasDe(d.nodo, d.archivo, padre) : [];
  }
  if (ts.isCallExpression(nodo)) {
    const f = nodo.expression;
    if (ts.isPropertyAccessExpression(f) && ['map', 'filter'].includes(f.name.text))
      return seguir(f.expression);
    // Una función que arma una sección: `unaSeccion('ventas', '/ventas', 'Ventas', PANTALLAS)`.
    const raiz = nodo.arguments.find((a) => ts.isStringLiteral(a) && a.text.startsWith('/'));
    if (!raiz) return [];
    const ruta = unir(padre, raiz.text);
    return [
      ruta,
      ...nodo.arguments.filter((a) => ts.isIdentifier(a)).flatMap((a) => rutasDe(a, archivo, ruta)),
    ];
  }
  if (!ts.isObjectLiteralExpression(nodo)) return [];
  const propiedad = (nombre) =>
    nodo.properties.find((p) => ts.isPropertyAssignment(p) && p.name.getText() === nombre)
      ?.initializer;
  const texto = propiedad('path') ?? propiedad('ruta');
  if (!texto || !ts.isStringLiteralLike(texto)) return [];
  const ruta = unir(padre, texto.text);
  const hijas = propiedad('children');
  return [ruta, ...(hijas ? rutasDe(hijas, archivo, ruta) : [])];
}

const unir = (padre, ruta) =>
  '/' +
  [padre, ruta.startsWith('/') ? ruta.slice(1) : ruta]
    .join('/')
    .split('/')
    .filter(Boolean)
    .join('/');

/** Todas las rutas de la aplicación (`app.routes.ts`, `secciones.ts` y los `rutas.ts`), con sus parámetros (`:id`). */
export function rutasDeLaAplicacion(app = APP) {
  const rutas = new Set(['/']);
  for (const [archivo, nombre] of [
    [join(app, 'app.routes.ts'), 'routes'],
    [join(app, 'cascaron/secciones.ts'), 'DATOS_SECCIONES'],
  ]) {
    const d = declaracion(nombre, archivo);
    for (const r of rutasDe(d.nodo, d.archivo, '')) rutas.add(r);
  }
  return [...rutas];
}

export function existeRuta(rutas, citada) {
  const partes = citada.split('/').filter(Boolean);
  return rutas.some((r) => {
    const patron = r.split('/').filter(Boolean);
    return (
      patron.length === partes.length &&
      patron.every((s, i) => s === partes[i] || (s.startsWith(':') && partes[i] !== ''))
    );
  });
}

// ---- permisos y mensajes ----

export function permisosDeclarados(archivo = PERMISOS) {
  return new Set(
    [...readFileSync(archivo, 'utf8').matchAll(/`([a-z]+(?:\.[a-z0-9_*]+)+)`/g)].map((m) => m[1]),
  );
}

const escapar = (t) => t.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

/** El texto de un mensaje como patrón: lo que se calcula al vuelo (`${…}`) vale por cualquier cosa. */
function patronDe(n) {
  if (ts.isStringLiteralLike(n)) return escapar(n.text);
  if (ts.isTemplateExpression(n))
    return (
      escapar(n.head.text) + n.templateSpans.map((s) => '.+?' + escapar(s.literal.text)).join('')
    );
  if (ts.isBinaryExpression(n) && n.operatorToken.kind === ts.SyntaxKind.PlusToken) {
    const izquierda = patronDe(n.left);
    const derecha = patronDe(n.right);
    return izquierda === null && derecha === null
      ? null
      : (izquierda ?? '.+?') + (derecha ?? '.+?');
  }
  if (ts.isArrowFunction(n) && !ts.isBlock(n.body)) return patronDe(n.body);
  if (ts.isParenthesizedExpression(n)) return patronDe(n.expression);
  return null;
}

/** Código de error → los patrones de sus textos, de todos los `*.mensajes.ts`. */
export function mensajesDeError(nucleo = NUCLEO) {
  const mensajes = new Map();
  for (const archivo of archivosDe(nucleo).filter((a) => a.endsWith('.mensajes.ts'))) {
    const visitar = (n) => {
      if (
        ts.isPropertyAssignment(n) &&
        ts.isStringLiteralLike(n.name) &&
        /\.|^BR-/.test(n.name.text)
      ) {
        const lista = mensajes.get(n.name.text) ?? [];
        const patron = patronDe(n.initializer);
        if (patron !== null) lista.push(patron);
        mensajes.set(n.name.text, lista);
      }
      ts.forEachChild(n, visitar);
    };
    visitar(fuente(archivo));
  }
  return mensajes;
}

// ---- el manual ----

function archivosDe(carpeta) {
  return readdirSync(carpeta, { withFileTypes: true }).flatMap((e) => {
    const ruta = join(carpeta, e.name);
    return e.isDirectory() ? archivosDe(ruta) : [ruta];
  });
}

const conBarras = (ruta) => ruta.split(sep).join('/');

/** Las líneas fuera de los bloques de código (los bloques quedan vacíos, para conservar el número de línea). */
function sinBloques(lineas) {
  let dentro = false;
  return lineas.map((l) => {
    if (/^\s*(```|~~~)/.test(l)) {
      dentro = !dentro;
      return '';
    }
    return dentro ? '' : l;
  });
}
const sinCodigo = (l) => l.replace(/`[^`]*`/g, ' ');

/** Las anclas de un archivo, como las genera GitHub. */
function anclasDe(archivo) {
  const vistas = new Map();
  const anclas = new Set();
  for (const l of sinBloques(readFileSync(archivo, 'utf8').split(/\r?\n/))) {
    const m = /^#{1,6}\s+(.*?)\s*$/.exec(l);
    if (!m) continue;
    const base = m[1]
      .replace(/\[([^\]]*)\]\([^)]*\)/g, '$1')
      .toLowerCase()
      .replace(/[^\p{L}\p{M}\p{N}\s_-]/gu, '')
      .replace(/ /g, '-');
    const n = vistas.get(base) ?? 0;
    vistas.set(base, n + 1);
    anclas.add(n ? `${base}-${n}` : base);
  }
  return anclas;
}

export function comprobar(carpeta, { textos, borrador = false } = {}) {
  const raiz = resolve(carpeta);
  const errores = [];
  const avisos = [];
  const nombre = (a) => conBarras(relative(raiz, a));
  const anotar = (lista, archivo, linea, regla, mensaje) =>
    lista.push({ archivo: nombre(archivo), linea, regla, mensaje });
  const rutas = rutasDeLaAplicacion();
  const permisos = permisosDeclarados();
  const mensajes = mensajesDeError();

  const todos = archivosDe(raiz);
  const citadas = new Set();

  const revisarPalabras = (archivo, lineas, conLista) => {
    let enLista = false;
    lineas.forEach((l, i) => {
      if (conLista && l.includes('<!-- lista-prohibida -->')) enLista = true;
      else if (conLista && l.includes('<!-- fin-lista-prohibida -->')) enLista = false;
      else if (!enLista) {
        const p = palabraProhibida(l);
        if (p) anotar(errores, archivo, i + 1, 1, `palabra prohibida «${p}»`);
      }
    });
  };

  // Regla 1 en los nombres de archivo y en el texto visible de las capturas.
  for (const a of todos) {
    const p = palabraProhibida(nombre(a));
    if (p) anotar(errores, a, 0, 1, `palabra prohibida «${p}» en el nombre del archivo`);
  }
  const visibles = todos.filter((a) => a.endsWith('.txt'));
  if (textos)
    visibles.push(
      ...archivosDe(resolve(textos)).filter((a) => a.endsWith('.txt') && !visibles.includes(a)),
    );
  for (const a of visibles) revisarPalabras(a, readFileSync(a, 'utf8').split(/\r?\n/), false);

  for (const archivo of todos.filter((a) => a.endsWith('.md'))) {
    const relativo = nombre(archivo);
    const base = relativo.split('/').pop();
    const crudas = readFileSync(archivo, 'utf8').split(/\r?\n/);
    revisarPalabras(archivo, crudas, relativo === 'GUIA-DE-ESTILO.md');
    const plantilla = base.startsWith('PLANTILLA-');
    const lineas = sinBloques(crudas);
    const despues = CARPETA_DESPUES.test(relativo);

    lineas.forEach((linea, i) => {
      const n = i + 1;
      // Reglas 3 y 7: rutas entre comillas invertidas.
      for (const m of linea.matchAll(/`(\/[a-z0-9:/_-]*)`/gi)) {
        const ruta = m[1];
        const excluida =
          ruta.split('/').some((s) => EXCLUIDAS_DE_LA_SUCURSAL.includes(s)) ||
          (!despues && DESPUES.some((d) => ruta === d || ruta.startsWith(d + '/')));
        if (excluida) anotar(errores, archivo, n, 7, `ruta excluida del manual: ${ruta}`);
        else if (!plantilla && !existeRuta(rutas, ruta))
          anotar(errores, archivo, n, 3, `la ruta ${ruta} no existe en la aplicación`);
      }
      if (plantilla) return;
      const texto = sinCodigo(linea);
      // Regla 2: imágenes citadas.
      const imagenes = [
        ...texto.matchAll(/!\[[^\]]*\]\(\s*([^)\s]+)[^)]*\)/g),
        ...texto.matchAll(/<img[^>]*\ssrc="([^"]+)"/g),
      ];
      for (const [, destino] of imagenes) {
        const ruta = resolve(dirname(archivo), destino);
        citadas.add(ruta);
        if (!/(^|\/)imagenes\//.test(destino))
          anotar(errores, archivo, n, 2, `la imagen ${destino} no está en imagenes/`);
        else if (!existsSync(ruta))
          anotar(borrador ? avisos : errores, archivo, n, 2, `falta la imagen ${destino}`);
      }
      // Regla 4: enlaces internos.
      for (const [, destino] of texto.matchAll(/(?<!!)\[[^\]]*\]\(\s*([^)\s]+)[^)]*\)/g)) {
        if (/^[a-z][a-z0-9+.-]*:/i.test(destino)) continue;
        const [camino, ancla] = destino.split('#');
        const otro = camino ? resolve(dirname(archivo), camino) : archivo;
        if (!existsSync(otro)) anotar(errores, archivo, n, 4, `el enlace ${destino} no resuelve`);
        else if (ancla && statSync(otro).isFile() && !anclasDe(otro).has(decodeURIComponent(ancla)))
          anotar(errores, archivo, n, 4, `el ancla de ${destino} no existe`);
      }
      // Regla 5: permisos y mensajes.
      for (const [, tipo, codigo] of texto.matchAll(/<!--\s*(permiso|error):\s*([^\s>]+)\s*-->/g)) {
        if (tipo === 'permiso') {
          if (!permisos.has(codigo))
            anotar(errores, archivo, n, 5, `el permiso ${codigo} no está en permisos.md`);
        } else if (!mensajes.has(codigo))
          anotar(errores, archivo, n, 5, `el error ${codigo} no está en los mensajes`);
        else if (!mensajes.get(codigo).some((p) => new RegExp(`«${p}»`).test(linea)))
          anotar(
            errores,
            archivo,
            n,
            5,
            `el texto citado de ${codigo} no es idéntico al de la pantalla`,
          );
      }
    });

    // Regla 6: secciones del capítulo y tabla de botones de la referencia.
    const enCapitulo = relativo.includes('/');
    if (enCapitulo && base === 'README.md')
      for (const seccion of SECCIONES_DE_CAPITULO)
        if (!lineas.some((l) => l.trim() === `## ${seccion}`))
          anotar(errores, archivo, 1, 6, `falta la sección «${seccion}»`);
    if (enCapitulo && base.startsWith('referencia')) {
      const celdas = (l) =>
        l
          .split('|')
          .map((c) => c.trim())
          .filter(Boolean)
          .join('|');
      if (!lineas.some((l) => celdas(l) === COLUMNAS_DE_PANTALLA.join('|')))
        anotar(errores, archivo, 1, 6, 'falta la tabla de botones y opciones');
    }
  }

  // Regla 2: imágenes que nadie cita.
  for (const a of todos)
    if (/(^|\/)imagenes\//.test(nombre(a)) && /\.(png|jpe?g|gif|svg|webp)$/i.test(a))
      if (!citadas.has(a)) anotar(errores, a, 0, 2, 'imagen que no cita ningún archivo');

  return { errores, avisos };
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  const args = process.argv.slice(2);
  const i = args.indexOf('--textos');
  const textos = i >= 0 ? args[i + 1] : undefined;
  const carpeta = args.find((a, j) => !a.startsWith('--') && (i < 0 || j !== i + 1));
  if (!carpeta || (i >= 0 && !textos)) {
    console.error('Uso: comprobar-manual.mjs <carpeta> [--textos <dir>] [--borrador]');
    process.exit(2);
  }
  const { errores, avisos } = comprobar(carpeta, { textos, borrador: args.includes('--borrador') });
  for (const a of avisos)
    console.log(`aviso ${a.archivo}:${a.linea} [regla ${a.regla}] ${a.mensaje}`);
  for (const e of errores) console.error(`${e.archivo}:${e.linea} [regla ${e.regla}] ${e.mensaje}`);
  console.log(`${errores.length} errores, ${avisos.length} avisos.`);
  process.exitCode = errores.length ? 1 : 0;
}
