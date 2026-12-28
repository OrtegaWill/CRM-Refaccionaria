/**
 * Detecta valores visuales escritos a mano (diseno-interfaz.md §3, IT-002 criterio 7): colores,
 * tamaños y sombras que no salen de un token. tokens.css es el único archivo que puede tenerlos.
 */

const COLORES_NOMBRADOS =
  'white|black|red|green|blue|gray|grey|orange|yellow|purple|pink|brown|cyan|magenta|navy|teal|silver|maroon|olive|lime|aqua|fuchsia';

function quitarComentarios(texto) {
  return texto.replace(/\/\*[\s\S]*?\*\//g, (m) => m.replace(/[^\n]/g, ' '));
}

function lineaDe(texto, indice) {
  return texto.slice(0, indice).split('\n').length;
}

/**
 * @param {string} texto contenido del archivo
 * @param {'css'|'html'|'ts'} tipo
 * @returns {{linea:number, problema:string}[]}
 */
export function buscarValoresSueltos(texto, tipo) {
  const limpio = tipo === 'css' ? quitarComentarios(texto) : texto;
  const hallazgos = [];
  const agregar = (indice, problema) =>
    hallazgos.push({ linea: lineaDe(limpio, indice), problema });

  // Colores hexadecimales: en CSS cualquiera; en html/ts solo los de 6 u 8 dígitos (#abc podría ser
  // una referencia de plantilla).
  const hex = tipo === 'css' ? /#[0-9a-fA-F]{3,8}\b/g : /#[0-9a-fA-F]{6}(?:[0-9a-fA-F]{2})?\b/g;
  for (const m of limpio.matchAll(hex)) agregar(m.index, `color hexadecimal ${m[0]}`);

  // Hexadecimales cortos (#abc, #abcd) en html y ts (IT-006, M-4). Una referencia de plantilla
  // (`<input #abc>`) o un campo privado (`this.#abc`) tiene la misma forma, así que solo se marcan
  // donde solo puede ser un color: después de comillas, dos puntos, paréntesis o coma, o dentro de
  // un atributo style.
  if (tipo !== 'css') {
    const corto = /#[0-9a-fA-F]{3,4}(?![0-9a-zA-Z_-])/g;
    const vistos = new Set();
    const marcar = (indice, texto) => {
      if (vistos.has(indice)) return;
      vistos.add(indice);
      agregar(indice, `color hexadecimal ${texto}`);
    };
    for (const m of limpio.matchAll(/(?<=['"`:(,]\s*)#[0-9a-fA-F]{3,4}(?![0-9a-zA-Z_-])/g)) {
      marcar(m.index, m[0]);
    }
    if (tipo === 'html') {
      for (const est of limpio.matchAll(/\bstyle\s*=\s*(["'])(.*?)\1/gs)) {
        const desde = est.index + est[0].indexOf(est[2]);
        for (const m of est[2].matchAll(corto)) marcar(desde + m.index, m[0]);
      }
    }
  }

  // Funciones de color.
  for (const m of limpio.matchAll(/\b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color-mix)\s*\(/g)) {
    agregar(m.index, `función de color ${m[0]}`);
  }

  if (tipo === 'css' || tipo === 'html') {
    // Color con nombre como valor de una propiedad de color.
    const nombrado = new RegExp(
      `(?:^|[;{\\s"'])(?:color|background|background-color|border|border-color|border-top|border-bottom|border-left|border-right|outline|fill|stroke)\\s*:\\s*[^;}"']*\\b(?:${COLORES_NOMBRADOS})\\b`,
      'gi',
    );
    for (const m of limpio.matchAll(nombrado))
      agregar(m.index, `color con nombre en «${m[0].trim()}»`);

    // Tamaños: solo 0, 1px y 2px (grosor de borde y de contorno); lo demás sale de un token.
    for (const m of limpio.matchAll(/(?<![\w.#-])(\d*\.?\d+)(px|rem|pt)\b/g)) {
      const valor = `${m[1]}${m[2]}`;
      if (valor === '1px' || valor === '2px') continue;
      if (/^0+(\.0+)?$/.test(m[1])) continue;
      // Condiciones de medios (puntos de quiebre) no son valores visuales.
      const antes = limpio.slice(Math.max(0, m.index - 40), m.index);
      if (/\(\s*(?:min|max)-(?:width|height)\s*:\s*$/.test(antes)) continue;
      agregar(m.index, `tamaño escrito a mano ${valor}`);
    }

    // Sombras: el valor solo puede ser none o combinar var(...) con ceros.
    for (const m of limpio.matchAll(/box-shadow\s*:\s*([^;}]*)/g)) {
      const resto = m[1]
        .replace(/var\([^)]*\)/g, '')
        .replace(/\b0\b/g, '')
        .replace(/\bnone\b|inherit|initial|unset/g, '')
        .replace(/[\s,]/g, '');
      if (resto !== '') agregar(m.index, `sombra escrita a mano «${m[1].trim()}»`);
    }
  }
  return hallazgos;
}

/** Variables CSS que el texto declara (`--x:`), sin comentarios. */
export function variablesDeclaradas(texto) {
  return new Set([...quitarComentarios(texto).matchAll(/(--[a-z0-9-]+)\s*:/gi)].map((m) => m[1]));
}

/**
 * IT-916: usos de `var(--x)` que no salen de `tokens.css` ni se declaran en el mismo archivo.
 * @param {string} texto contenido del archivo
 * @param {Set<string>} tokens variables de `tokens.css`
 * @param {Set<string>} permitidas variables que pone un componente desde fuera (p. ej. `--plantilla`)
 * @returns {{linea:number, problema:string}[]}
 */
export function variablesSinToken(texto, tokens, permitidas = new Set()) {
  const limpio = quitarComentarios(texto);
  const locales = variablesDeclaradas(limpio);
  const hallazgos = [];
  for (const m of limpio.matchAll(/var\(\s*(--[a-z0-9-]+)/gi)) {
    const v = m[1];
    if (tokens.has(v) || locales.has(v) || permitidas.has(v)) continue;
    hallazgos.push({ linea: lineaDe(limpio, m.index), problema: `variable ${v} que no es token` });
  }
  return hallazgos;
}
