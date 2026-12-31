/**
 * IT-768: detectores de accesibilidad compartidos por las guardas estáticas (IT-673 y IT-669).
 * Trabajan sobre la fuente de las plantillas (en línea en los `.ts`), por patrón. No son `describe`:
 * un `.prueba.mjs` no importa a otro, así que las guardas importan de aquí.
 */

function nombrado(a) {
  return /\baria-label(?:ledby)?\s*=|\[attr\.aria-label(?:ledby)?\]\s*=|\[aria-label\]\s*=/.test(a);
}

const ETIQUETA = /<(input|select|textarea)\b[^>]*>/gs;

const escapar = (t) => t.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

/**
 * IT-1401: `<label [attr.for]="…">` cuya expresión menciona la expresión enlazada del campo
 * (`[id]="x"`), como en `[attr.for]="buscable() ? idControl : null"` con `[id]="idControl"`.
 */
function etiquetaEnlazada(texto, idEnlazado) {
  const nombre = new RegExp(`(?<![\\w.$])${escapar(idEnlazado.trim())}(?![\\w$])`);
  for (const l of texto.matchAll(/<label\b[^>]*>/gs)) {
    const para = /\[attr\.for\]\s*=\s*"([^"]+)"/.exec(l[0]);
    if (para && nombre.test(para[1])) return true;
  }
  return false;
}

/** Campos sin nombre accesible: ni aria-label, ni `<label>` que los envuelva, ni `for`/`id`. */
export function camposSinEtiqueta(texto) {
  const malos = [];
  for (const m of texto.matchAll(ETIQUETA)) {
    const tag = m[0];
    if (/\btype\s*=\s*"(hidden|checkbox-oculto)"/.test(tag) || nombrado(tag)) continue;
    const antes = texto.slice(0, m.index);
    if (antes.lastIndexOf('<label') > antes.lastIndexOf('</label>')) continue;
    const id = /\bid\s*=\s*"([^"]+)"/.exec(tag) ?? /\[id\]\s*=\s*"([^"]+)"/.exec(tag);
    if (id && new RegExp(`for\\s*=\\s*"${escapar(id[1])}"|\\[for\\]`).test(texto)) continue;
    const enlazado = /\[id\]\s*=\s*"([^"]+)"/.exec(tag);
    if (enlazado && etiquetaEnlazada(texto, enlazado[1])) continue;
    malos.push(tag.slice(0, 80));
  }
  return malos;
}

/** Botones sin texto visible (solo icono) y sin nombre accesible. */
export function botonesSinNombre(texto) {
  const malos = [];
  for (const m of texto.matchAll(/<button\b([^>]*)>(.*?)<\/button>/gs)) {
    const visible = m[2]
      .replace(/<svg\b[^>]*>(?:<\/svg>)?/gs, '')
      .replace(/<[^>]+>/g, '')
      .trim();
    if (!visible && !nombrado(m[1])) malos.push(m[0].slice(0, 80));
  }
  return malos;
}

/** Tablas cuyo `<th>` no declara `scope`. */
export function encabezadosSinScope(texto) {
  return (texto.match(/<th\b[^>]*>/g) ?? []).filter((t) => !/\bscope\s*=/.test(t));
}

/** Tablas sin `<caption>` ni `aria-label`/`aria-labelledby`. */
export function tablasSinNombre(texto) {
  const malos = [];
  for (const m of texto.matchAll(/<table\b([^>]*)>([\s\S]*?)<\/table>/g)) {
    if (!nombrado(m[1]) && !/<caption\b/.test(m[2])) malos.push(m[0].slice(0, 80));
  }
  return malos;
}

/** Cualquier elemento con una clase `error…` (error, error-campo, error-dialogo…) sin rol anunciado. */
export function erroresSinAnuncio(texto) {
  return (
    texto.match(/<[a-z][\w-]*\b[^>]*\bclass="[^"]*\berror[\w-]*\b[^"]*"[^>]*>/g) ?? []
  ).filter((t) => !/\brole\s*=|aria-live/.test(t));
}

/** `<ui-campo>` sin `etiqueta`: el componente pinta la etiqueta de ahí. */
export function camposUiSinEtiqueta(texto) {
  return (texto.match(/<ui-campo\b[^>]*>/gs) ?? []).filter(
    (t) => !/\[?etiqueta\]?\s*=|\[attr\.aria-label\]|\baria-label\s*=/.test(t),
  );
}
