import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';

/**
 * IT-673: accesibilidad de las pantallas de ventas, caja e inventarios de la sucursal, revisada
 * sobre la fuente de las plantillas (en línea en los `.ts`). Campos con etiqueta, botones de icono
 * con nombre, errores anunciados, tablas con `th scope` y nombre. Los detectores buscan por patrón
 * (cualquier clase `error*`), no por un texto exacto.
 */
const ETIQUETA = /<(input|select|textarea)\b[^>]*>/gs;

function nombrado(a) {
  return /\baria-label(?:ledby)?\s*=|\[attr\.aria-label(?:ledby)?\]\s*=|\[aria-label\]\s*=/.test(a);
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
    if (
      id &&
      new RegExp(`for\\s*=\\s*"${id[1].replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}"|\\[for\\]`).test(
        texto,
      )
    )
      continue;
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

export function plantillasSucursal() {
  return archivosDe(
    ['aplicacion/src/app/ventas', 'aplicacion/src/app/inventarios'],
    ['.ts'],
  ).filter((p) => p.texto.includes('template'));
}

describe('Accesibilidad de ventas, caja e inventarios (IT-673)', () => {
  const plantillas = plantillasSucursal();

  it('hay plantillas que revisar', () => {
    expect(plantillas.length).toBeGreaterThan(30);
  });

  for (const p of plantillas) {
    it(`${p.ruta}: campos, botones, errores y tablas accesibles`, () => {
      expect(camposSinEtiqueta(p.texto)).toEqual([]);
      expect(camposUiSinEtiqueta(p.texto)).toEqual([]);
      expect(botonesSinNombre(p.texto)).toEqual([]);
      expect(encabezadosSinScope(p.texto)).toEqual([]);
      expect(tablasSinNombre(p.texto)).toEqual([]);
      expect(erroresSinAnuncio(p.texto)).toEqual([]);
    });
  }

  it('los detectores marcan lo que se quitó', () => {
    expect(camposSinEtiqueta('<input type="text" />')).toHaveLength(1);
    expect(camposSinEtiqueta('<label>X <input type="text" /></label>')).toHaveLength(0);
    expect(camposSinEtiqueta('<input aria-label="X" />')).toHaveLength(0);
    expect(botonesSinNombre('<button uiBoton><svg [lucideIcon]="i"></svg></button>')).toHaveLength(
      1,
    );
    expect(botonesSinNombre('<button aria-label="C"><svg></svg></button>')).toHaveLength(0);
    expect(botonesSinNombre('<button>Guardar</button>')).toHaveLength(0);
    expect(camposUiSinEtiqueta('<ui-campo [valor]="v" />')).toHaveLength(1);
    expect(camposUiSinEtiqueta('<ui-campo etiqueta="A" />')).toHaveLength(0);
    expect(encabezadosSinScope('<th>A</th>')).toHaveLength(1);
    expect(encabezadosSinScope('<th scope="col">A</th>')).toHaveLength(0);
    expect(tablasSinNombre('<table><tr><th>A</th></tr></table>')).toHaveLength(1);
    expect(tablasSinNombre('<table aria-label="X"><tr></tr></table>')).toHaveLength(0);
    expect(tablasSinNombre('<table><caption>X</caption></table>')).toHaveLength(0);
    expect(erroresSinAnuncio('<p class="error-campo" data-x>{{ m }}</p>')).toHaveLength(1);
    expect(erroresSinAnuncio('<span class="error-cobro x">t</span>')).toHaveLength(1);
    expect(erroresSinAnuncio('<p class="error-campo" role="alert">t</p>')).toHaveLength(0);
  });
});
