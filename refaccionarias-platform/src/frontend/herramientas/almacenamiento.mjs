/**
 * Vigila que los tokens de sesión nunca lleguen al almacenamiento del navegador (IT-012,
 * criterio 2; seguridad: tokens solo en memoria). Busca las APIs de almacenamiento en el código
 * propio de `bibliotecas/nucleo` y de la aplicación. La única excepción es el tema claro/oscuro
 * (`nucleo/tema/` y el guion de `index.html`), que guarda una preferencia visual, no un secreto.
 *
 * Segunda excepción, más estrecha (IT-017; SPEC-SYN-001 §9, ADR-016): `nucleo/dispositivo/almacen-identidad.ts`
 * puede usar SOLO IndexedDB, para el par de claves de la PC (la privada es no extraíble) y su identificador.
 * Ahí siguen prohibidos localStorage, sessionStorage, cookies y caché, y en el resto del código también
 * IndexedDB. Ningún token, permiso ni contraseña se guarda en ninguna parte.
 */

/** Cada API que puede dejar un token fuera de la memoria. */
export const APIS_DE_ALMACENAMIENTO = [
  { nombre: 'localStorage', patron: /\blocalStorage\b/ },
  { nombre: 'sessionStorage', patron: /\bsessionStorage\b/ },
  { nombre: 'indexedDB', patron: /\bindexedDB\b/i },
  { nombre: 'cookie', patron: /\bcookie\b/i },
  { nombre: 'caches', patron: /\bcaches\s*\.\s*(?:open|put|add)/ },
  { nombre: 'Storage', patron: /\bStorage\b(?!Event)/ },
];

/** Rutas (relativas a src/frontend) que pueden usar almacenamiento: solo el tema. */
export const EXCEPCIONES = [/^bibliotecas\/nucleo\/tema\//, /^aplicacion\/src\/index\.html$/];

/** Excepciones por API: el archivo puede usar solo las APIs que se listan, no todas. */
export const EXCEPCIONES_POR_API = [
  { ruta: /^bibliotecas\/nucleo\/dispositivo\/almacen-identidad\.ts$/, apis: ['indexedDB'] },
  // IT-033 e IT-038: el diario común de envíos guarda solo identificadores (clave y operación) para recuperar una respuesta
  // perdida; lo usan cobros, compras y lo que venga, cada uno con su clave. Y la memoria de sesión de la pestaña, solo para
  // conservar su dueño (un identificador aleatorio) al recargarla. Es la única excepción: los módulos no tocan el navegador.
  {
    ruta: /^bibliotecas\/nucleo\/comun\/diario-de-envios\.ts$/,
    apis: ['localStorage', 'sessionStorage'],
  },
  // DEC-294: preferencia visual del formato del comprobante (80 mm, Carta o 58 mm), por equipo; sin tokens ni datos del negocio.
  {
    ruta: /^aplicacion\/src\/app\/ventas\/comprobante-carta\.preferencia\.ts$/,
    apis: ['localStorage'],
  },
  // El arranque común de las pruebas solo vacía el almacenamiento entre una prueba y otra; no guarda nada (no entra en la compilación).
  {
    ruta: /^aplicacion\/src\/pruebas\/arranque\.ts$/,
    apis: ['localStorage', 'sessionStorage'],
  },
];

function quitarComentarios(texto) {
  return texto
    .replace(/\/\*[\s\S]*?\*\//g, (m) => m.replace(/[^\n]/g, ' '))
    .replace(/<!--[\s\S]*?-->/g, (m) => m.replace(/[^\n]/g, ' '))
    .replace(/(^|[^:])\/\/[^\n]*/g, '$1');
}

/**
 * @param {string} texto contenido del archivo
 * @returns {{linea:number, api:string}[]}
 */
export function buscarAlmacenamiento(texto, ruta = '') {
  const limpio = quitarComentarios(texto);
  const permitidas = EXCEPCIONES_POR_API.find((e) => e.ruta.test(ruta))?.apis ?? [];
  const hallazgos = [];
  limpio.split('\n').forEach((linea, i) => {
    for (const { nombre, patron } of APIS_DE_ALMACENAMIENTO) {
      if (permitidas.includes(nombre)) continue;
      if (patron.test(linea)) hallazgos.push({ linea: i + 1, api: nombre });
    }
  });
  return hallazgos;
}

export function esExcepcion(ruta) {
  return EXCEPCIONES.some((e) => e.test(ruta));
}
