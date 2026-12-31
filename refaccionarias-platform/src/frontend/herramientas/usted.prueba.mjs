import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { archivosDe, RAIZ } from './archivos.mjs';

/**
 * IT-1404: guarda del «usted». La regla de Ortega pide pasos formales en la pantalla y en el
 * manual («seleccione», «escriba», «presione»); se aplicó a mano (IT-1275 a IT-1289, IT-1326,
 * IT-1334, IT-1346, IT-1370, IT-1400, IT-1408). Esta prueba evita que un texto vuelva a «tú».
 *
 * - Pantallas: `aplicacion/src/app/**` y `bibliotecas/**` (`.ts` y `.html`, sin `*.spec.ts`).
 *   Se quitan los comentarios (`//`, `/* *\/`, `<!-- -->`) y solo se revisa el texto entre
 *   comillas y el de plantilla; identificadores y código quedan fuera.
 * - Capturas del manual: `docs/manual-usuario/*\/imagenes/*.txt` (texto completo).
 */

/** (a) Marcas inequívocas de «tú». `tu` cuenta solo seguido de otra palabra (posesivo). */
const INEQUIVOCAS = [
  'puedes',
  'debes',
  'tienes que',
  'quieres',
  'necesitas',
  'podrás',
  'deberás',
  'asegúrate',
  'tus',
];
/** (b) Imperativos de «tú» que el «usted» reemplazó. */
const IMPERATIVOS = [
  'escribe',
  'elige',
  'selecciona',
  'presiona',
  'pulsa',
  'reintenta',
  'inténtalo',
  'vuelve a intentar',
  'consulta si',
  'revisa que',
  'pídele',
  'avísale',
  // IT-1445: los que se escaparon a IT-1370 e IT-1404.
  'pides',
  'déjalo',
  'reenvía',
];

const LETRA = '[\\p{L}\\p{N}_]';
const escapar = (s) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&').replace(/ /g, '\\s+');
const MARCAS = new RegExp(
  `(?<!${LETRA})(?:${[...INEQUIVOCAS, ...IMPERATIVOS].map(escapar).join('|')}|tu(?=\\s+\\p{L}))(?!${LETRA})`,
  'giu',
);

/**
 * Excepciones: archivo (relativo a `src/frontend`), texto exacto donde aparece la marca y motivo.
 * Solo para presente de «usted» o tercera persona que coincide con un imperativo de tú
 * («si elige», «el autorizador escribe»). Cada entrada se justifica en el reporte de su ficha.
 */
export const EXCEPCIONES = [
  {
    archivo: 'aplicacion/src/app/autorizacion/dialogo-autorizacion.ts',
    texto: 'El autorizador escribe su acceso',
    motivo: 'Tercera persona («el autorizador escribe»), no imperativo de tú.',
  },
  {
    archivo: 'aplicacion/src/app/autorizacion/dialogo-autorizacion.ts',
    texto: 'Si elige «Esperar a otra persona»',
    motivo: 'Presente de «usted» («si [usted] elige»), no imperativo de tú.',
  },
  {
    archivo: 'aplicacion/src/app/compras/cotizacion-comparacion.ts',
    texto: 'no elige proveedor ni crea',
    motivo: 'Tercera persona («la comparación no elige»), no imperativo de tú.',
  },
  {
    archivo: '../../docs/manual-usuario/compras/imagenes/06-comparacion.txt',
    texto: 'no elige proveedor ni crea',
    motivo:
      'Captura del mismo texto de cotizacion-comparacion.ts: tercera persona, no imperativo de tú.',
  },
  {
    archivo: 'aplicacion/src/app/inventarios/conteo-detalle.ts',
    texto: 'Si escribe una cantidad,',
    motivo: 'Presente de «usted» («si [usted] escribe»), no imperativo de tú.',
  },
];

/** Marcas de «tú» en un texto ya visible: `[{ marca, indice }]`. */
export function marcasTu(texto) {
  const salida = [];
  for (const m of texto.matchAll(MARCAS)) {
    const antes = texto.slice(0, m.index);
    const despues = texto.slice(m.index + m[0].length);
    // Pasiva o tercera persona: «se elige», «lo escribe», «la selecciona», «le pulsa».
    if (/(?<!\p{L})(?:se|lo|la|le)\s+$/iu.test(antes)) continue;
    // Identificador: `x.puedes`, `puedes:`, `selecciona(`, `data-elige-x`, salida `(escribe)=`.
    if (antes.endsWith('.') || /^[:(]/.test(despues)) continue;
    if (antes.endsWith('-') || despues.startsWith('-')) continue;
    if (/[([]$/.test(antes) && /^[)\]]/.test(despues)) continue;
    salida.push({ marca: m[0], indice: m.index });
  }
  return salida;
}

/** Quita los comentarios HTML de un texto de plantilla, conservando los saltos de línea. */
function sinComentariosHtml(texto) {
  return texto.replace(/<!--[\s\S]*?-->/g, (c) => c.replace(/[^\n]/g, ' '));
}

const ANTES_DE_EXPRESION_REGULAR =
  /[(,=:[!&|?{};+\-*%<>~^]$|(?:^|[^\p{L}\p{N}_$])(?:return|typeof|case|of|in)$/u;

/**
 * Textos visibles de una fuente TypeScript: el contenido de cada cadena (`'…'`, `"…"`) y las
 * partes de texto de cada plantilla (`` `…` ``), sin comentarios ni código. Las expresiones
 * `${…}` se recorren como código, así que sus cadenas también cuentan.
 * Devuelve `[{ texto, inicio }]`, con `inicio` como posición en la fuente.
 */
export function textosDeTs(fuente) {
  const salida = [];
  let i = 0;
  const n = fuente.length;
  // Pila de llaves: cada `${` abre una expresión que vuelve a la plantilla al cerrar su `}`.
  const pila = [];

  const leerCadena = (comilla) => {
    const inicio = ++i;
    let texto = '';
    while (i < n && fuente[i] !== comilla && fuente[i] !== '\n') {
      if (fuente[i] === '\\') {
        texto += '  ';
        i += 2;
        continue;
      }
      texto += fuente[i++];
    }
    i++;
    salida.push({ texto, inicio });
  };

  // Lee texto de plantilla desde `i` hasta el cierre `` ` `` o hasta un `${`.
  const leerPlantilla = () => {
    const inicio = i;
    let texto = '';
    while (i < n) {
      if (fuente[i] === '\\') {
        texto += '  ';
        i += 2;
      } else if (fuente[i] === '`') {
        i++;
        salida.push({ texto: sinComentariosHtml(texto), inicio });
        return;
      } else if (fuente[i] === '$' && fuente[i + 1] === '{') {
        i += 2;
        pila.push('plantilla');
        salida.push({ texto: sinComentariosHtml(texto), inicio });
        return;
      } else {
        texto += fuente[i++];
      }
    }
    salida.push({ texto: sinComentariosHtml(texto), inicio });
  };

  let previo = '';
  while (i < n) {
    const c = fuente[i];
    if (c === '/' && fuente[i + 1] === '/') {
      while (i < n && fuente[i] !== '\n') i++;
    } else if (c === '/' && fuente[i + 1] === '*') {
      const fin = fuente.indexOf('*/', i + 2);
      i = fin < 0 ? n : fin + 2;
    } else if (c === '/' && ANTES_DE_EXPRESION_REGULAR.test(previo.trimEnd() || '(')) {
      // Expresión regular: se salta hasta su `/` final (fuera de clases `[…]`).
      i++;
      let clase = false;
      while (i < n && fuente[i] !== '\n') {
        if (fuente[i] === '\\') i++;
        else if (fuente[i] === '[') clase = true;
        else if (fuente[i] === ']') clase = false;
        else if (fuente[i] === '/' && !clase) break;
        i++;
      }
      i++;
      previo = 'x';
    } else if (c === "'" || c === '"') {
      leerCadena(c);
      previo = 'x';
    } else if (c === '`') {
      i++;
      leerPlantilla();
      previo = 'x';
    } else if (c === '{') {
      pila.push('llave');
      i++;
      previo = '{';
    } else if (c === '}') {
      i++;
      if (pila.pop() === 'plantilla') leerPlantilla();
      previo = pila.length ? 'x' : '}';
    } else {
      if (!/\s/.test(c)) previo = (previo + c).slice(-12);
      else previo += c;
      i++;
    }
  }
  return salida;
}

/** Textos visibles de una plantilla `.html`: todo, salvo los comentarios. */
export function textosDeHtml(fuente) {
  return [{ texto: sinComentariosHtml(fuente), inicio: 0 }];
}

const lineaDe = (fuente, indice) => fuente.slice(0, indice).split('\n').length;

/**
 * IT-1445: una excepción cubre solo la marca que cae dentro de su texto, no la línea entera;
 * otra marca en la misma línea sigue contando.
 */
export function cubre(fuente, texto, posicion, largo) {
  for (let i = fuente.indexOf(texto); i !== -1; i = fuente.indexOf(texto, i + 1)) {
    if (i <= posicion && posicion + largo <= i + texto.length) return true;
  }
  return false;
}

/** Hallazgos de «tú» en un archivo: `[{ ruta, linea, marca, texto }]`, sin las excepciones. */
export function hallazgosEn(ruta, fuente, textos) {
  const salida = [];
  for (const { texto, inicio } of textos) {
    for (const { marca, indice } of marcasTu(texto)) {
      const posicion = inicio + indice;
      const lineaTexto = fuente.split('\n')[lineaDe(fuente, posicion) - 1].trim();
      const exceptuado = EXCEPCIONES.some(
        (e) => e.archivo === ruta && cubre(fuente, e.texto, posicion, marca.length),
      );
      if (!exceptuado) {
        salida.push({ ruta, linea: lineaDe(fuente, inicio + indice), marca, texto: lineaTexto });
      }
    }
  }
  return salida;
}

function capturasDelManual() {
  const manual = join(RAIZ, '..', '..', 'docs', 'manual-usuario');
  const salida = [];
  for (const capitulo of readdirSync(manual)) {
    const imagenes = join(manual, capitulo, 'imagenes');
    if (!statSync(join(manual, capitulo)).isDirectory()) continue;
    let nombres;
    try {
      nombres = readdirSync(imagenes);
    } catch {
      continue;
    }
    for (const nombre of nombres.filter((x) => x.endsWith('.txt'))) {
      const ruta = `../../docs/manual-usuario/${capitulo}/imagenes/${nombre}`;
      salida.push({ ruta, texto: readFileSync(join(imagenes, nombre), 'utf8') });
    }
  }
  return salida;
}

describe('Guarda del «usted» (IT-1404)', () => {
  const pantallas = archivosDe(['aplicacion/src/app', 'bibliotecas'], ['.ts', '.html']).filter(
    (a) => !a.ruta.endsWith('.prueba.mjs'),
  );
  const capturas = capturasDelManual();

  it('hay pantallas y capturas que revisar', () => {
    expect(pantallas.length).toBeGreaterThan(100);
    expect(capturas.length).toBeGreaterThan(100);
  });

  it('ningún texto de pantalla está en «tú»', () => {
    const hallazgos = pantallas.flatMap((a) =>
      hallazgosEn(
        a.ruta,
        a.texto,
        a.ruta.endsWith('.html') ? textosDeHtml(a.texto) : textosDeTs(a.texto),
      ),
    );
    expect(hallazgos).toEqual([]);
  });

  it('ninguna captura del manual está en «tú»', () => {
    const hallazgos = capturas.flatMap((c) =>
      hallazgosEn(c.ruta, c.texto, [{ texto: c.texto, inicio: 0 }]),
    );
    expect(hallazgos).toEqual([]);
  });

  it('cada excepción dice archivo, texto y motivo', () => {
    for (const e of EXCEPCIONES) {
      expect(e.archivo && e.texto && e.motivo).toBeTruthy();
    }
  });

  describe('casos de la propia guarda', () => {
    it('IT-1445: una excepción cubre solo la marca de su texto, no otra en la misma línea', () => {
      const ruta = 'aplicacion/src/app/compras/cotizacion-comparacion.ts';
      const exceptuada = 'La comparación no elige proveedor ni crea órdenes.';
      expect(hallazgosEn(ruta, exceptuada, [{ texto: exceptuada, inicio: 0 }])).toEqual([]);
      const conOtra = `${exceptuada} Elige uno.`;
      expect(
        hallazgosEn(ruta, conOtra, [{ texto: conOtra, inicio: 0 }]).map((h) => h.marca),
      ).toEqual(['Elige']);
    });

    it.each([
      'Elige un concepto',
      'consulta si ya está registrada',
      'tus datos',
      'Balata: pides 6, hay 2',
      'Déjalo vacío si el negocio aún no define ese valor.',
      'Si la carga se interrumpe, reenvía el mismo archivo',
    ])('marca «%s»', (texto) => {
      expect(marcasTu(texto)).toHaveLength(1);
    });

    it.each([
      'Elija un concepto',
      'Se elige por nombre',
      'no se escribe nada hasta que usted aplica',
      'readonly puedes: string',
      '<p data-elige-proveedor>',
      '(escribe)="programarBusqueda($event)"',
      'Balata: pide 6, hay 2',
      'Déjelo vacío si el negocio aún no define ese valor.',
      'Reenvíe el mismo archivo para continuar',
    ])('no marca «%s»', (texto) => {
      expect(marcasTu(texto)).toEqual([]);
    });

    it('en TypeScript solo revisa cadenas y plantillas, sin comentarios ni identificadores', () => {
      const fuente = [
        '// Elige un concepto',
        '/* tus datos */',
        'readonly puedes: string;',
        "const a = 'Elige un concepto';",
        'const b = `<!-- tus datos --><p>${x ? "consulta si ya está" : ""}</p>`;',
        "const r = /'Elige/;",
      ].join('\n');
      const hallazgos = hallazgosEn('x.ts', fuente, textosDeTs(fuente));
      expect(hallazgos.map((h) => [h.linea, h.marca])).toEqual([
        [4, 'Elige'],
        [5, 'consulta si'],
      ]);
    });

    it('en HTML quita los comentarios', () => {
      const fuente = '<!-- Elige uno -->\n<p>Elija uno</p>\n<p>Selecciona uno</p>';
      expect(hallazgosEn('x.html', fuente, textosDeHtml(fuente)).map((h) => h.linea)).toEqual([3]);
    });
  });
});
