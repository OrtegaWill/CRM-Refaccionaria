// Comprobación del manual de usuario de la sucursal (IT-1150, parte A). Uso, desde `src/frontend`:
//   node herramientas/manual/comprobar-manual.mjs <carpeta> [--textos <dir>] [--borrador] [--pendientes <archivo>]
// Falla (código 1, con «archivo:línea») si se rompe alguna de las siete reglas de la ficha:
//   1. palabra prohibida (sin distinguir mayúsculas ni acentos) en el texto, en un nombre de archivo, en un texto
//      alternativo o en el texto visible de una captura (`<dir>/**/*.txt` y los `.txt` junto a las imágenes);
//   2. imagen citada que no existe en `imagenes/`, o imagen de `imagenes/` que nadie cita (con `--borrador`, la que
//      falta es aviso y no falla; con `--pendientes <archivo>`, solo la que está en esa lista es aviso, ver abajo);
//   3. ruta citada entre comillas invertidas que no existe en la aplicación (`app.routes.ts`, `secciones.ts` y los
//      `rutas.ts` de cada módulo, con su raíz);
//   4. enlace interno que no resuelve (archivo o ancla);
//   5. `<!-- permiso: x -->` que no está en `docs/02-requirements/permisos.md`, o `<!-- error: x -->` que no está en
//      `bibliotecas/nucleo/**/*.mensajes.ts` ni en `aplicacion/src/app/taller/*.mensajes.ts` (IT-1333) o cuyo texto, citado «así» en la misma línea, no es idéntico (en las
//      carpetas de `MENSAJES_POR_CARPETA`, al del módulo del capítulo si ahí está la clave; IT-1318);
//   6. capítulo sin las secciones de `PLANTILLA-CAPITULO.md`, o referencia sin la tabla de botones de
//      `PLANTILLA-PANTALLA.md`;
//   7. algo excluido: las rutas multisucursal, Taller o la autorización de equipos fuera de un capítulo marcado
//      `<!-- capitulo: despues -->`.
// Excepciones, documentadas en `docs/manual-usuario/GUIA-DE-ESTILO.md`: el bloque de la guía entre
// `<!-- palabras-prohibidas:inicio -->` y `<!-- palabras-prohibidas:fin -->` (la lista misma) no cuenta para la regla 1,
// y las plantillas (`PLANTILLA-*.md` de la raíz del manual) solo pasan la regla 1: sus marcadores no son reales.
// Imágenes pendientes de la regla 2 (IT-1303): mientras dure la fase de capturas, la lista explícita
// `herramientas/manual/imagenes-pendientes.txt` (una ruta por línea, relativa a la carpeta del manual, con `/`; las
// líneas con `#` son comentarios) nombra las imágenes citadas que todavía no se capturan: esas son aviso. Una imagen
// que falta y no está en la lista sigue siendo error, y una de la lista que ya existe también lo es (hay que quitarla
// de la lista), así que la lista solo se achica: cada PR de capturas borra las líneas de las imágenes que trae.
// Condición de retiro: se quita al cerrar la pasada final de capturas de win-claude.
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { basename, dirname, extname, join, relative, resolve } from 'node:path';
import ts from 'typescript';
import { conBarras, rutaDe } from '../rutas.mjs';

const FRONTEND = rutaDe('../../', import.meta.url);
const APP = join(FRONTEND, 'aplicacion', 'src', 'app');
const PERMISOS_MD = join(FRONTEND, '..', '..', 'docs', '02-requirements', 'permisos.md');
const NUCLEO = join(FRONTEND, 'bibliotecas', 'nucleo');
/** Regla 5 (IT-1333): las rutas de `MENSAJES_POR_CARPETA` que empiezan con `app/` son relativas a esta carpeta. */
const FUENTES_APLICACION = join(FRONTEND, 'aplicacion', 'src');
/** Regla 5 (IT-1333): carpetas de la aplicación cuyos `*.mensajes.ts` se leen además de los del núcleo. */
const MENSAJES_DE_LA_APLICACION = Object.freeze([join(APP, 'taller')]);

/** Regla 1: la lista vive solo aquí (la prueba la fija y la compara con la de la guía de estilo). */
export const PALABRAS_PROHIBIDAS = Object.freeze([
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
]);

/** Regla 7: subsecciones multisucursal (fuera del manual de la sucursal) y rutas de los capítulos «después». */
export const RUTAS_MULTISUCURSAL = Object.freeze([
  'existencia-red',
  'solicitudes-red',
  'traspasos-red',
  'recepcion-red',
  'cierre-red',
]);
export const RUTAS_DESPUES = Object.freeze(['/taller', '/autorizar-equipo']);

const MARCA_DESPUES = /<!--\s*capitulo:\s*despues\s*-->/;
const EXENCION_INICIO = /<!--\s*palabras-prohibidas:inicio\s*-->/;
const EXENCION_FIN = /<!--\s*palabras-prohibidas:fin\s*-->/;
const IMAGEN = /\.(png|jpe?g|gif|webp|svg)$/i;
const CARPETA_IMAGENES = 'imagenes';
/** Lista de imágenes pendientes de la regla 2 (IT-1303); se quita al cerrar la pasada final de capturas de win-claude. */
export const IMAGENES_PENDIENTES = rutaDe('./imagenes-pendientes.txt', import.meta.url);
/** Cómo se nombra la lista en los errores cuando llega como opción y no de un archivo. */
const LISTA_SIN_ARCHIVO = 'opción pendientes';

/** Minúsculas y sin acentos ni diéresis: «Demostración» y «DEMOSTRACION» se comparan igual. */
export const normalizar = (texto) => texto.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();

const escapar = (t) => t.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

/** Las que también se buscan en femenino («ficticia»). No «demo»: su femenino plural sería «demás». */
const CON_FEMENINO = new Set(['ficticio']);

// Cada palabra se busca entera (no dentro de «demora» ni «ejemplar»), con su plural y, si es adjetivo, su femenino.
const PATRONES = PALABRAS_PROHIBIDAS.map((palabra) => {
  const base = normalizar(palabra);
  const cuerpo = CON_FEMENINO.has(palabra)
    ? `${escapar(base.slice(0, -1)).replace(/ /g, '\\s+')}(?:o|a|os|as)`
    : `${escapar(base).replace(/ /g, '\\s+')}(?:s|es)?`;
  return { palabra, patron: new RegExp(`(?<![\\p{L}\\p{N}])${cuerpo}(?![\\p{L}\\p{N}])`, 'u') };
});

/** Las palabras prohibidas (tal como están en la lista) que aparecen en el texto. */
export function buscarPalabrasProhibidas(texto) {
  const t = normalizar(texto);
  return PATRONES.filter(({ patron }) => patron.test(t)).map(({ palabra }) => palabra);
}

// ---------------------------------------------------------------------------------------------------------------
// Fuentes: rutas, permisos y mensajes del código.

const ARCHIVOS_DE_RUTAS = new Set(['app.routes.ts', 'secciones.ts', 'rutas.ts']);
const SIN_VALOR = undefined;

/**
 * Evaluador mínimo de TypeScript, solo lo que usan los archivos de rutas: literales, arreglos con `...`, objetos,
 * constantes, importaciones entre archivos de rutas, funciones flecha, `.map`, `.filter`, `.find`, `.slice`, `?:`,
 * `===`, `!==`, `&&` y `||`. Lo demás (guardias, `import()`, servicios) vale «sin valor» y no se ejecuta.
 */
function crearEvaluador() {
  const modulos = new Map();

  function modulo(archivo) {
    if (modulos.has(archivo)) return modulos.get(archivo);
    const fuente = ts.createSourceFile(
      archivo,
      readFileSync(archivo, 'utf8'),
      ts.ScriptTarget.Latest,
      true,
    );
    const entorno = { padre: null, valores: new Map() };
    modulos.set(archivo, entorno);
    for (const s of fuente.statements) {
      if (ts.isImportDeclaration(s) && ts.isStringLiteral(s.moduleSpecifier)) {
        const espec = s.moduleSpecifier.text;
        const destino = espec.startsWith('.') ? resolve(dirname(archivo), `${espec}.ts`) : null;
        const usable = destino && existsSync(destino) && ARCHIVOS_DE_RUTAS.has(basename(destino));
        const nombres = s.importClause?.namedBindings;
        if (!nombres || !ts.isNamedImports(nombres)) continue;
        for (const e of nombres.elements) {
          const original = (e.propertyName ?? e.name).text;
          entorno.valores.set(e.name.text, {
            perezoso: () => (usable ? buscar(modulo(destino), original) : SIN_VALOR),
          });
        }
      } else if (ts.isVariableStatement(s)) {
        for (const d of s.declarationList.declarations) {
          if (ts.isIdentifier(d.name) && d.initializer) {
            const inicial = d.initializer;
            entorno.valores.set(d.name.text, { perezoso: () => evaluar(inicial, entorno) });
          }
        }
      } else if (ts.isFunctionDeclaration(s) && s.name) {
        entorno.valores.set(s.name.text, { valor: funcion(s, entorno) });
      }
    }
    return entorno;
  }

  function buscar(entorno, nombre) {
    for (let e = entorno; e; e = e.padre) {
      const v = e.valores.get(nombre);
      if (!v) continue;
      if ('valor' in v) return v.valor;
      if (v.evaluando) return SIN_VALOR;
      v.evaluando = true;
      v.valor = v.perezoso();
      return v.valor;
    }
    return SIN_VALOR;
  }

  const funcion = (nodo, entorno) => ({ esFuncion: true, nodo, entorno });

  function llamar(f, args) {
    if (!f?.esFuncion) return SIN_VALOR;
    const entorno = { padre: f.entorno, valores: new Map() };
    f.nodo.parameters.forEach((p, i) => {
      if (ts.isIdentifier(p.name)) entorno.valores.set(p.name.text, { valor: args[i] });
    });
    const cuerpo = f.nodo.body;
    if (!cuerpo) return SIN_VALOR;
    if (!ts.isBlock(cuerpo)) return evaluar(cuerpo, entorno);
    const retorno = cuerpo.statements.find(ts.isReturnStatement);
    return retorno?.expression ? evaluar(retorno.expression, entorno) : SIN_VALOR;
  }

  function metodo(receptor, nombre, args) {
    if (Array.isArray(receptor)) {
      const f = args[0];
      if (nombre === 'map') return receptor.map((x, i) => llamar(f, [x, i]));
      if (nombre === 'filter') return receptor.filter((x, i) => llamar(f, [x, i]));
      if (nombre === 'find') return receptor.find((x, i) => llamar(f, [x, i]));
      if (nombre === 'concat') return receptor.concat(...args.filter(Array.isArray));
    }
    if (typeof receptor === 'string' && nombre === 'slice') return receptor.slice(...args);
    return SIN_VALOR;
  }

  function evaluar(n, entorno) {
    try {
      return evaluarNodo(n, entorno);
    } catch {
      return SIN_VALOR;
    }
  }

  function evaluarNodo(n, entorno) {
    if (ts.isStringLiteral(n) || ts.isNoSubstitutionTemplateLiteral(n)) return n.text;
    if (ts.isNumericLiteral(n)) return Number(n.text);
    if (n.kind === ts.SyntaxKind.TrueKeyword) return true;
    if (n.kind === ts.SyntaxKind.FalseKeyword) return false;
    if (n.kind === ts.SyntaxKind.NullKeyword) return null;
    if (ts.isIdentifier(n)) return buscar(entorno, n.text);
    if (
      ts.isParenthesizedExpression(n) ||
      ts.isAsExpression(n) ||
      ts.isSatisfiesExpression(n) ||
      ts.isNonNullExpression(n) ||
      ts.isTypeAssertionExpression(n)
    )
      return evaluar(n.expression, entorno);
    if (ts.isArrayLiteralExpression(n)) {
      const salida = [];
      for (const e of n.elements) {
        if (ts.isSpreadElement(e)) {
          const v = evaluar(e.expression, entorno);
          if (Array.isArray(v)) salida.push(...v);
        } else salida.push(evaluar(e, entorno));
      }
      return salida;
    }
    if (ts.isObjectLiteralExpression(n)) {
      const salida = {};
      for (const p of n.properties) {
        if (ts.isPropertyAssignment(p)) {
          const clave = ts.isIdentifier(p.name) || ts.isStringLiteral(p.name) ? p.name.text : null;
          if (clave !== null) salida[clave] = evaluar(p.initializer, entorno);
        } else if (ts.isShorthandPropertyAssignment(p)) {
          salida[p.name.text] = buscar(entorno, p.name.text);
        } else if (ts.isSpreadAssignment(p)) {
          const v = evaluar(p.expression, entorno);
          if (v && typeof v === 'object') Object.assign(salida, v);
        }
      }
      return salida;
    }
    if (ts.isArrowFunction(n) || ts.isFunctionExpression(n)) return funcion(n, entorno);
    if (ts.isPropertyAccessExpression(n)) {
      const v = evaluar(n.expression, entorno);
      return v !== null && typeof v === 'object' && !v.esFuncion ? v[n.name.text] : SIN_VALOR;
    }
    if (ts.isCallExpression(n)) {
      const args = n.arguments.map((a) => evaluar(a, entorno));
      if (ts.isPropertyAccessExpression(n.expression)) {
        const receptor = evaluar(n.expression.expression, entorno);
        return metodo(receptor, n.expression.name.text, args);
      }
      return llamar(evaluar(n.expression, entorno), args);
    }
    if (ts.isConditionalExpression(n))
      return evaluar(n.condition, entorno)
        ? evaluar(n.whenTrue, entorno)
        : evaluar(n.whenFalse, entorno);
    if (ts.isPrefixUnaryExpression(n) && n.operator === ts.SyntaxKind.ExclamationToken)
      return !evaluar(n.operand, entorno);
    if (ts.isBinaryExpression(n)) {
      const op = n.operatorToken.kind;
      const a = evaluar(n.left, entorno);
      if (op === ts.SyntaxKind.AmpersandAmpersandToken) return a && evaluar(n.right, entorno);
      if (op === ts.SyntaxKind.BarBarToken) return a || evaluar(n.right, entorno);
      const b = evaluar(n.right, entorno);
      if (op === ts.SyntaxKind.EqualsEqualsEqualsToken) return a === b;
      if (op === ts.SyntaxKind.ExclamationEqualsEqualsToken) return a !== b;
      if (op === ts.SyntaxKind.PlusToken) return a + b;
    }
    return SIN_VALOR;
  }

  return { modulo, buscar };
}

const unir = (prefijo, tramo) =>
  tramo ? `${prefijo.replace(/\/$/, '')}/${tramo}` : prefijo || '/';

/**
 * Regla 3: las rutas de la aplicación, completas desde la raíz (`/clientes/terceros/:id`). Se leen de `app.routes.ts`
 * siguiendo sus importaciones a `secciones.ts` y a los `rutas.ts` de cada módulo, y se suman las secciones del riel.
 */
export function extraerRutas(carpetaApp = APP) {
  const { modulo, buscar } = crearEvaluador();
  const rutas = new Set();
  const recorrer = (lista, prefijo) => {
    if (!Array.isArray(lista)) return;
    for (const r of lista) {
      if (!r || typeof r !== 'object' || typeof r.path !== 'string') continue;
      const completa = unir(prefijo, r.path);
      rutas.add(completa);
      recorrer(r.children, completa);
    }
  };
  recorrer(buscar(modulo(join(carpetaApp, 'app.routes.ts')), 'routes'), '');
  const secciones = buscar(modulo(join(carpetaApp, 'cascaron', 'secciones.ts')), 'DATOS_SECCIONES');
  for (const s of Array.isArray(secciones) ? secciones : [])
    if (typeof s?.ruta === 'string') rutas.add(s.ruta);
  return rutas;
}

/** ¿La ruta citada existe? Un tramo `:x` de la aplicación acepta cualquier tramo citado (`:id` o un valor). */
export function rutaExiste(cita, rutas) {
  const limpia = cita.replace(/[?#].*$/, '').replace(/(.)\/$/, '$1');
  if (rutas.has(limpia)) return true;
  const tramos = limpia.split('/');
  for (const r of rutas) {
    const t = r.split('/');
    if (t.length === tramos.length && t.every((x, i) => x === tramos[i] || x.startsWith(':')))
      return true;
  }
  return false;
}

/** Regla 5: los códigos de permiso entre comillas invertidas de `permisos.md`. */
export function cargarPermisos(archivo = PERMISOS_MD) {
  const permisos = new Set();
  for (const [, c] of readFileSync(archivo, 'utf8').matchAll(/`([a-z][\w-]*(?:\.[\w*-]+)+)`/g))
    permisos.add(c);
  return permisos;
}

function archivosBajo(dir, filtro) {
  const salida = [];
  if (!existsSync(dir)) return salida;
  for (const nombre of readdirSync(dir).sort()) {
    const ruta = join(dir, nombre);
    if (statSync(ruta).isDirectory()) salida.push(...archivosBajo(ruta, filtro));
    else if (filtro(nombre)) salida.push(ruta);
  }
  return salida;
}

/**
 * Regla 5 (IT-1318): carpeta de capítulos del manual → los `*.mensajes.ts` de su módulo, relativos a
 * `bibliotecas/nucleo` y con `/`. La cita de un capítulo de estas carpetas se compara primero con los textos de esos
 * archivos; si la clave no está en ellos, vale la de cualquier archivo. Solo van las carpetas sin duda sobre su módulo;
 * las que no están aceptan el texto de cualquier archivo: administración, configuración y primeros pasos (varios
 * módulos). Anticipos, caja, clientes, devoluciones y mostrador entraron con IT-1321, al corregir sus 13 citas.
 * Los mensajes de las pantallas de la aplicación (IT-1333; hoy solo `aplicacion/src/app/taller/`) se nombran con su
 * ruta relativa a `aplicacion/src`, que empieza con `app/` (p. ej. `app/taller/calidad.mensajes.ts`); ninguna carpeta
 * del núcleo se llama `app`, así que el prefijo no se confunde con una ruta de `bibliotecas/nucleo`.
 */
export const MENSAJES_POR_CARPETA = Object.freeze({
  anticipos: Object.freeze(['ventas/anticipos.mensajes.ts']),
  'busqueda-por-vehiculo': Object.freeze(['automotriz/automotriz.mensajes.ts']),
  caja: Object.freeze(['pos/pos.mensajes.ts']),
  catalogo: Object.freeze(['catalogo/catalogo.mensajes.ts']),
  clientes: Object.freeze(['terceros/terceros.mensajes.ts', 'automotriz/automotriz.mensajes.ts']),
  compras: Object.freeze(['compras/compras.mensajes.ts']),
  'conteos-y-ajustes': Object.freeze(['inventarios/inventarios.mensajes.ts']),
  cotizaciones: Object.freeze(['ventas/cotizaciones.mensajes.ts']),
  'credito-y-cobranza': Object.freeze(['finanzas/finanzas.mensajes.ts']),
  'cuentas-por-pagar': Object.freeze(['finanzas/finanzas.mensajes.ts']),
  devoluciones: Object.freeze(['ventas/devoluciones.mensajes.ts']),
  existencias: Object.freeze(['inventarios/inventarios.mensajes.ts']),
  mostrador: Object.freeze(['ventas/ventas.mensajes.ts']),
  reportes: Object.freeze(['reportes/reportes.mensajes.ts']),
  seguimiento: Object.freeze(['crm/crm.mensajes.ts']),
  taller: Object.freeze([
    'taller/taller.mensajes.ts',
    'app/taller/actividades.mensajes.ts',
    'app/taller/calidad.mensajes.ts',
    'app/taller/cierre.mensajes.ts',
    'app/taller/entrega.mensajes.ts',
    'app/taller/presupuesto.mensajes.ts',
    'app/taller/surtido.mensajes.ts',
  ]),
  'traspasos-entre-sucursales': Object.freeze(['inventarios/inventarios.mensajes.ts']),
});

/** Regla 5: los textos de la clave que valen en la carpeta (los de su módulo si los hay; si no, los de todos). */
export function textosQueValen(porArchivo, carpeta) {
  const todos = [...new Set([...porArchivo.values()].flatMap((t) => [...t]))];
  const propios = (MENSAJES_POR_CARPETA[carpeta] ?? []).flatMap((a) => [
    ...(porArchivo.get(a) ?? []),
  ]);
  return propios.length > 0 ? [...new Set(propios)] : todos;
}

/**
 * Regla 5: código → (archivo `*.mensajes.ts`, relativo a `dir` y con `/`) → textos
 * (`'clave': 'texto'` y `const NOMBRE = 'texto'`). Con `dir` por omisión (el núcleo) se leen también los de las
 * carpetas de `aplicacion` (IT-1333), nombrados relativos a `aplicacion/src` (`app/taller/…`); con otro `dir`, solo
 * los de `dir` y los de las carpetas de `adicionales`.
 */
export function cargarMensajes(
  dir = NUCLEO,
  adicionales = dir === NUCLEO ? MENSAJES_DE_LA_APLICACION : [],
) {
  const mensajes = new Map();
  let deArchivo = '';
  const agregar = (clave, texto) => {
    if (!mensajes.has(clave)) mensajes.set(clave, new Map());
    const porArchivo = mensajes.get(clave);
    if (!porArchivo.has(deArchivo)) porArchivo.set(deArchivo, new Set());
    porArchivo.get(deArchivo).add(texto);
  };
  const texto = (n) => {
    if (ts.isStringLiteral(n) || ts.isNoSubstitutionTemplateLiteral(n)) return n.text;
    if (ts.isParenthesizedExpression(n)) return texto(n.expression);
    if (ts.isBinaryExpression(n) && n.operatorToken.kind === ts.SyntaxKind.PlusToken) {
      const a = texto(n.left);
      const b = texto(n.right);
      return a !== null && b !== null ? a + b : null;
    }
    return null;
  };
  const archivos = [
    ...archivosBajo(dir, (n) => n.endsWith('.mensajes.ts')).map((a) => [a, relative(dir, a)]),
    ...adicionales.flatMap((d) =>
      archivosBajo(d, (n) => n.endsWith('.mensajes.ts')).map((a) => [
        a,
        relative(FUENTES_APLICACION, a),
      ]),
    ),
  ];
  for (const [archivo, ruta] of archivos) {
    deArchivo = conBarras(ruta);
    const fuente = ts.createSourceFile(
      archivo,
      readFileSync(archivo, 'utf8'),
      ts.ScriptTarget.Latest,
    );
    const visitar = (n) => {
      if (ts.isPropertyAssignment(n) && (ts.isStringLiteral(n.name) || ts.isIdentifier(n.name))) {
        const t = texto(n.initializer);
        if (t !== null) agregar(n.name.text, t);
      } else if (ts.isVariableDeclaration(n) && ts.isIdentifier(n.name) && n.initializer) {
        const t = texto(n.initializer);
        if (t !== null) agregar(n.name.text, t);
      }
      ts.forEachChild(n, visitar);
    };
    visitar(fuente);
  }
  return mensajes;
}

let fuentesDelRepositorio = null;
/** Las tres fuentes del código, leídas una sola vez. */
export function fuentesDelCodigo() {
  fuentesDelRepositorio ??= {
    rutas: extraerRutas(),
    permisos: cargarPermisos(),
    mensajes: cargarMensajes(),
  };
  return fuentesDelRepositorio;
}

// ---------------------------------------------------------------------------------------------------------------
// Markdown.

/** Quita los tramos entre comillas invertidas (lo citado como código no es enlace, imagen ni comentario). */
const sinCodigo = (linea) => linea.replace(/`[^`]*`/g, '');

/** Ancla al estilo de GitHub: minúsculas, sin puntuación, espacios por guiones; las repetidas llevan -1, -2… */
export function anclaDe(titulo) {
  return titulo
    .replace(/`([^`]*)`/g, '$1')
    .replace(/!?\[([^\]]*)\]\([^)]*\)/g, '$1')
    .replace(/<[^>]+>/g, '')
    .replace(/[*~]/g, '')
    .trim()
    .toLowerCase()
    .replace(/[^\p{L}\p{M}\p{N}\p{Pc} -]/gu, '')
    .replace(/ /g, '-');
}

/** Una ruta de la lista de pendientes, en forma POSIX y sin `./` al inicio. */
const rutaPendiente = (ruta) =>
  ruta
    .trim()
    .replace(/\\/g, '/')
    .replace(/^(\.\/)+/, '');

/**
 * Regla 2 (IT-1303): las entradas de una lista de imágenes pendientes, `{ ruta, linea }`, sin comentarios (`#`), sin
 * líneas vacías y sin repetidas.
 */
export function leerPendientes(archivo = IMAGENES_PENDIENTES) {
  const vistas = new Set();
  const salida = [];
  readFileSync(archivo, 'utf8')
    .split(/\r?\n/)
    .forEach((l, i) => {
      const ruta = rutaPendiente(l);
      if (!ruta || ruta.startsWith('#') || vistas.has(ruta)) return;
      vistas.add(ruta);
      salida.push({ ruta, linea: i + 1 });
    });
  return salida;
}

/** Las líneas de un Markdown, con su número y si están dentro de un bloque de código cercado. */
function lineasDe(texto) {
  let cerca = null;
  return texto.split(/\r?\n/).map((linea, i) => {
    const m = linea.match(/^\s*(`{3,}|~{3,})/);
    let enCodigo = cerca !== null;
    if (m) {
      if (cerca === null) cerca = m[1][0];
      else if (m[1][0] === cerca) cerca = null;
      enCodigo = true;
    }
    return { linea, numero: i + 1, enCodigo };
  });
}

function anclasDe(archivo, cache) {
  if (cache.has(archivo)) return cache.get(archivo);
  const anclas = new Set();
  const vistas = new Map();
  for (const { linea, enCodigo } of lineasDe(readFileSync(archivo, 'utf8'))) {
    if (enCodigo) continue;
    const h = linea.match(/^#{1,6}\s+(.*?)\s*#*\s*$/);
    if (h) {
      const base = anclaDe(h[1]);
      const n = vistas.get(base) ?? 0;
      vistas.set(base, n + 1);
      anclas.add(n === 0 ? base : `${base}-${n}`);
    }
    for (const [, id] of linea.matchAll(/<a\s+(?:id|name)="([^"]+)"/g)) anclas.add(id);
  }
  cache.set(archivo, anclas);
  return anclas;
}

/** La raíz del manual: la carpeta (o la primera de sus superiores) con `PLANTILLA-CAPITULO.md`; si no hay, la carpeta. */
function raizDelManual(carpeta) {
  for (let d = carpeta; ; d = dirname(d)) {
    if (existsSync(join(d, 'PLANTILLA-CAPITULO.md'))) return d;
    if (dirname(d) === d) return carpeta;
  }
}

/** Las secciones `## ` de la plantilla de capítulo y las celdas del encabezado de la tabla de botones. */
function leerPlantillas(raiz) {
  const capitulo = join(raiz, 'PLANTILLA-CAPITULO.md');
  const pantalla = join(raiz, 'PLANTILLA-PANTALLA.md');
  const secciones = existsSync(capitulo)
    ? readFileSync(capitulo, 'utf8')
        .split(/\r?\n/)
        .filter((l) => /^## /.test(l))
        .map((l) => l.slice(3).trim())
    : null;
  const encabezado = existsSync(pantalla)
    ? (readFileSync(pantalla, 'utf8')
        .split(/\r?\n/)
        .map(celdas)
        .find((c) => c?.some((x) => normalizar(x) === 'boton u opcion')) ?? null)
    : null;
  return { secciones, encabezado };
}

/** Las celdas de una fila de tabla Markdown, o `null` si la línea no es una fila. */
function celdas(linea) {
  if (!/^\s*\|.*\|\s*$/.test(linea)) return null;
  return linea
    .trim()
    .slice(1, -1)
    .split('|')
    .map((c) => c.trim());
}

// ---------------------------------------------------------------------------------------------------------------
// Comprobación.

/**
 * Revisa la carpeta del manual (o la de un capítulo) y devuelve `{ errores, avisos, revisados }`; cada error es
 * `{ archivo, linea, regla, mensaje }` con la ruta absoluta del archivo.
 * `pendientes` (IT-1303): rutas de imágenes relativas a la carpeta del manual, con `/`, que pueden faltar (aviso);
 * `listaPendientes`: el archivo de donde se leen (si no se da `pendientes`) y con el que se nombran en los errores.
 */
export function comprobarManual(
  carpeta,
  { textos, borrador = false, fuentes, pendientes, listaPendientes } = {},
) {
  const raizCarpeta = resolve(carpeta);
  const raiz = raizDelManual(raizCarpeta);
  const entradasPendientes =
    pendientes !== undefined
      ? [...pendientes].map((ruta) => ({ ruta: rutaPendiente(ruta), linea: 1 }))
      : listaPendientes !== undefined
        ? leerPendientes(listaPendientes)
        : [];
  const lineaDe = new Map();
  for (const e of entradasPendientes) if (!lineaDe.has(e.ruta)) lineaDe.set(e.ruta, e.linea);
  const { rutas, permisos, mensajes } = fuentes ?? fuentesDelCodigo();
  const errores = [];
  const avisos = [];
  const error = (archivo, linea, regla, mensaje) =>
    errores.push({ archivo, linea, regla, mensaje });
  const prohibidas = (archivo, linea, texto, donde) => {
    for (const p of buscarPalabrasProhibidas(texto))
      error(archivo, linea, 1, `palabra prohibida «${p}» ${donde}`);
  };

  const todos = archivosBajo(raizCarpeta, () => true);
  const enRaiz = (a) => dirname(a) === raiz;
  const esPlantilla = (a) => enRaiz(a) && /^PLANTILLA-.*\.md$/.test(basename(a));
  const esGuia = (a) => enRaiz(a) && basename(a) === 'GUIA-DE-ESTILO.md';
  const enImagenes = (a) => basename(dirname(a)) === CARPETA_IMAGENES;
  /** La carpeta de capítulos (primer tramo bajo la raíz del manual) de un archivo; `''` en la raíz. */
  const carpetaDe = (a) => (enRaiz(a) ? '' : conBarras(relative(raiz, a)).split('/')[0]);

  // Regla 1 en los nombres: cada tramo de la ruta dentro de la carpeta.
  for (const a of todos)
    prohibidas(a, 1, conBarras(relative(raizCarpeta, a)), 'en el nombre del archivo');

  const citadas = new Set();
  const cacheAnclas = new Map();
  const { secciones, encabezado } = leerPlantillas(raiz);

  for (const archivo of todos.filter((a) => extname(a) === '.md')) {
    const lineas = lineasDe(readFileSync(archivo, 'utf8'));
    const plantilla = esPlantilla(archivo);
    const despues = lineas.some((l) => !l.enCodigo && MARCA_DESPUES.test(sinCodigo(l.linea)));
    let exento = false;

    for (const { linea, numero, enCodigo } of lineas) {
      const visible = enCodigo ? '' : sinCodigo(linea);

      // Regla 1, con la única excepción del bloque de la lista en la guía de estilo.
      if (EXENCION_INICIO.test(visible) || EXENCION_FIN.test(visible)) {
        if (!esGuia(archivo))
          error(archivo, numero, 1, 'la exención de palabras solo vale en GUIA-DE-ESTILO.md');
        else if (EXENCION_INICIO.test(visible)) {
          if (exento) error(archivo, numero, 1, 'exención abierta dos veces');
          exento = true;
          continue;
        } else {
          if (!exento) error(archivo, numero, 1, 'exención cerrada sin abrir');
          exento = false;
          continue;
        }
      }
      if (!exento || !esGuia(archivo)) prohibidas(archivo, numero, linea, 'en el texto');

      // Regla 7: en todo el texto, también en código, salvo en las plantillas y los capítulos «después».
      if (!plantilla && !despues) {
        const t = linea.toLowerCase();
        for (const r of RUTAS_MULTISUCURSAL)
          if (new RegExp(`(?<![\\w-])${r}(?![\\w-])`).test(t))
            error(
              archivo,
              numero,
              7,
              `documenta lo multisucursal («${r}»), que no es de la sucursal`,
            );
        for (const r of RUTAS_DESPUES)
          if (new RegExp(`(?<![\\w-])${escapar(r)}(?![\\w-])`).test(t))
            error(
              archivo,
              numero,
              7,
              `«${r}» solo va en un capítulo marcado <!-- capitulo: despues -->`,
            );
      }

      if (plantilla || enCodigo) continue;

      // Regla 2: imágenes citadas, dentro de `imagenes/` y existentes.
      for (const m of visible.matchAll(
        /!\[[^\]]*\]\(\s*<?([^)\s>]+)>?(?:\s+"[^"]*")?\s*\)|<img\b[^>]*\bsrc="([^"]+)"/g,
      )) {
        const destino = m[1] ?? m[2];
        if (/^[a-z]+:/i.test(destino)) {
          error(archivo, numero, 2, `imagen externa «${destino}»: va en ${CARPETA_IMAGENES}/`);
          continue;
        }
        const ruta = resolve(dirname(archivo), decodeURI(destino));
        citadas.add(ruta);
        if (basename(dirname(ruta)) !== CARPETA_IMAGENES)
          error(archivo, numero, 2, `la imagen «${destino}» no está en ${CARPETA_IMAGENES}/`);
        else if (!existsSync(ruta)) {
          if (lineaDe.has(conBarras(relative(raiz, ruta))))
            avisos.push({
              archivo,
              linea: numero,
              regla: 2,
              mensaje: `imagen pendiente «${destino}» (IT-1303)`,
            });
          else if (borrador)
            avisos.push({
              archivo,
              linea: numero,
              regla: 2,
              mensaje: `falta la imagen «${destino}»`,
            });
          else error(archivo, numero, 2, `la imagen «${destino}» no existe`);
        }
      }

      // Regla 3: rutas entre comillas invertidas.
      for (const [, codigo] of linea.matchAll(/`([^`]+)`/g)) {
        const cita = codigo.trim();
        if (/^\/[\w:./?#=&-]*$/.test(cita) && !rutaExiste(cita, rutas))
          error(archivo, numero, 3, `la ruta «${cita}» no existe en la aplicación`);
      }

      // Regla 4: enlaces internos (no las imágenes).
      for (const m of visible.matchAll(
        /(?<!!)\[[^\]]*\]\(\s*<?([^)\s>]+)>?(?:\s+"[^"]*")?\s*\)/g,
      )) {
        const destino = m[1];
        if (/^[a-z][a-z0-9+.-]*:/i.test(destino)) continue;
        const [parte, ancla] = destino.split('#');
        const objetivo = parte ? resolve(dirname(archivo), decodeURI(parte)) : archivo;
        if (!existsSync(objetivo)) {
          error(archivo, numero, 4, `el enlace «${destino}» lleva a un archivo que no existe`);
          continue;
        }
        if (ancla !== undefined && (!statSync(objetivo).isFile() || extname(objetivo) !== '.md'))
          error(
            archivo,
            numero,
            4,
            `el enlace «${destino}» pide un ancla en algo que no es un .md`,
          );
        else if (
          ancla !== undefined &&
          !anclasDe(objetivo, cacheAnclas).has(decodeURIComponent(ancla))
        )
          error(archivo, numero, 4, `el enlace «${destino}» lleva a un ancla que no existe`);
      }

      // Regla 5: permisos y mensajes de error.
      for (const [, codigo] of visible.matchAll(/<!--\s*permiso:\s*([^\s>]+)\s*-->/g))
        if (!permisos.has(codigo))
          error(archivo, numero, 5, `el permiso «${codigo}» no está en permisos.md`);
      for (const [, codigo] of visible.matchAll(/<!--\s*error:\s*([^\s>]+)\s*-->/g)) {
        const porArchivo = mensajes.get(codigo);
        if (!porArchivo) {
          error(archivo, numero, 5, `el mensaje «${codigo}» no está en ningún *.mensajes.ts`);
          continue;
        }
        const textosDelCodigo = textosQueValen(porArchivo, carpetaDe(archivo));
        if (!textosDelCodigo.some((t) => linea.includes(`«${t}»`)))
          error(
            archivo,
            numero,
            5,
            `el texto del mensaje «${codigo}» no es idéntico; debe decir «${textosDelCodigo[0]}»`,
          );
      }
    }
    if (exento) error(archivo, lineas.length, 1, 'exención de palabras sin cerrar');

    // Regla 6: capítulos y referencias (los .md de las carpetas de capítulo, debajo de la raíz del manual).
    if (enRaiz(archivo) || enImagenes(archivo) || basename(archivo) === 'README.md') continue;
    const titulos = lineas.filter((l) => !l.enCodigo && /^## /.test(l.linea));
    if (/^referencia.*\.md$/.test(basename(archivo))) {
      if (!encabezado) {
        error(archivo, 1, 6, 'no se encontró PLANTILLA-PANTALLA.md con la tabla de botones');
        continue;
      }
      const iguales = (c) =>
        c && c.length === encabezado.length && c.every((x, i) => x === encabezado[i]);
      const filas = lineas
        .filter((l) => !l.enCodigo && iguales(celdas(l.linea)))
        .map((l) => l.numero);
      if (titulos.length === 0 && filas.length === 0)
        error(archivo, 1, 6, `la referencia no tiene la tabla «${encabezado.join(' | ')}»`);
      titulos.forEach((t, i) => {
        const fin = titulos[i + 1]?.numero ?? Infinity;
        if (!filas.some((f) => f > t.numero && f < fin))
          error(archivo, t.numero, 6, `la pantalla no tiene la tabla «${encabezado.join(' | ')}»`);
      });
    } else {
      if (!secciones) {
        error(archivo, 1, 6, 'no se encontró PLANTILLA-CAPITULO.md');
        continue;
      }
      const tiene = titulos.map((l) => l.linea.slice(3).trim());
      let desde = 0;
      for (const s of secciones) {
        const i = tiene.indexOf(s, desde);
        if (i === -1)
          error(archivo, 1, 6, `falta la sección «## ${s}» (o no va en el orden de la plantilla)`);
        else desde = i + 1;
      }
    }
  }

  // Regla 2: imágenes que nadie cita.
  for (const a of todos.filter((x) => enImagenes(x) && IMAGEN.test(x)))
    if (!citadas.has(a)) error(a, 1, 2, 'imagen que ningún archivo cita');

  // Regla 2 (IT-1303): la lista de pendientes solo se achica; la imagen que ya llegó se quita de la lista.
  const lista = listaPendientes !== undefined ? resolve(listaPendientes) : LISTA_SIN_ARCHIVO;
  for (const [ruta, linea] of lineaDe)
    if (existsSync(resolve(raiz, ruta)))
      error(
        lista,
        linea,
        2,
        `la imagen pendiente «${ruta}» ya existe: quítela de la lista de pendientes`,
      );

  // Regla 1 en el texto visible de las capturas.
  const visibles = new Set(todos.filter((x) => enImagenes(x) && extname(x) === '.txt'));
  if (textos)
    for (const t of archivosBajo(resolve(textos), (n) => n.endsWith('.txt'))) visibles.add(t);
  for (const t of visibles) {
    readFileSync(t, 'utf8')
      .split(/\r?\n/)
      .forEach((l, i) => prohibidas(t, i + 1, l, 'en el texto visible de la captura'));
  }

  return { errores, avisos, revisados: todos.length + (textos ? visibles.size : 0) };
}

// ---------------------------------------------------------------------------------------------------------------
// Línea de comandos.

export function ejecutar(argv, salida = console) {
  const args = [...argv];
  let textos;
  let borrador = false;
  let listaPendientes;
  const posicionales = [];
  while (args.length) {
    const a = args.shift();
    if (a === '--borrador') borrador = true;
    else if (a === '--textos') textos = args.shift();
    else if (a === '--pendientes') listaPendientes = args.shift() ?? '';
    else posicionales.push(a);
  }
  if (
    posicionales.length !== 1 ||
    (textos !== undefined && !textos) ||
    (listaPendientes !== undefined && !listaPendientes)
  ) {
    salida.error(
      'Uso: node herramientas/manual/comprobar-manual.mjs <carpeta> [--textos <dir>] [--borrador] [--pendientes <archivo>]',
    );
    return 2;
  }
  const carpeta = posicionales[0];
  if (!existsSync(carpeta) || !statSync(carpeta).isDirectory()) {
    salida.error(`No existe la carpeta ${carpeta}`);
    return 2;
  }
  if (textos && !existsSync(textos)) {
    salida.error(`No existe la carpeta de textos ${textos}`);
    return 2;
  }
  if (listaPendientes && !(existsSync(listaPendientes) && statSync(listaPendientes).isFile())) {
    salida.error(`No existe la lista de pendientes ${listaPendientes}`);
    return 2;
  }
  const { errores, avisos, revisados } = comprobarManual(carpeta, {
    textos,
    borrador,
    listaPendientes,
  });
  const donde = (a) => conBarras(relative(process.cwd(), a)) || '.';
  for (const x of avisos)
    salida.warn(`${donde(x.archivo)}:${x.linea}: aviso [regla ${x.regla}] ${x.mensaje}`);
  for (const x of errores)
    salida.error(`${donde(x.archivo)}:${x.linea}: [regla ${x.regla}] ${x.mensaje}`);
  if (errores.length) {
    salida.error(`Manual con ${errores.length} error(es) en ${revisados} archivo(s).`);
    return 1;
  }
  salida.log(
    `Manual en orden: ${revisados} archivo(s) revisados${avisos.length ? `, ${avisos.length} aviso(s)` : ''}.`,
  );
  return 0;
}

const directo =
  process.argv[1] && resolve(process.argv[1]) === rutaDe('./comprobar-manual.mjs', import.meta.url);
if (directo) process.exitCode = ejecutar(process.argv.slice(2));
