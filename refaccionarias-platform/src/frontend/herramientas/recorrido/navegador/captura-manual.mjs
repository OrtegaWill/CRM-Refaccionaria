// Captura de escritorio para el manual de usuario (IT-1150, parte B). La usan los guiones de capítulo
// `navegador/manual-<m>.mjs` (IT-1297, IT-1298, IT-1299…), que corren DENTRO del contenedor de Playwright bajo el recorrido
// `manual` (`navegador/manual.mjs`). Cada captura deja dos archivos con el mismo nombre en la carpeta `imagenes/` del capítulo:
//   <nombre>.png  la página tal como se ve (solo tema claro, sin cursor de texto ni animaciones);
//   <nombre>.txt  el texto visible (`body.innerText`), que `comprobar-manual.mjs` revisa con la regla 1 (palabras prohibidas).
// La carpeta de salida dentro del contenedor es `/fotos/manual-usuario/<carpeta>/imagenes` (`/fotos` es `--capturas`): la misma
// ruta que `refaccionarias-platform/docs/manual-usuario`, para copiar el artefacto encima sin renombrar nada.
//
// Misma idea que `capturar` de `movil.mjs` (IT-1128), que no se edita: aquí la página ya viene abierta y con sesión (se llega
// con clics; nunca `page.goto`, que perdería la sesión), así que `ruta` no se abre: se comprueba que la pantalla sea esa.
// Este archivo no importa `playwright-core` ni `lib.mjs` al cargarse (lib lee `/pw/siembra.json`), para probarlo en Node.
import { mkdir, writeFile } from 'node:fs/promises';
import { isAbsolute, join } from 'node:path';

/** Los perfiles del manual. `escritorio` es el de los capítulos de PC (la PC normal de mostrador, decisión 4 de la cola). */
export const PERFILES = Object.freeze({
  escritorio: Object.freeze({ width: 1366, height: 768 }),
  'escritorio-grande': Object.freeze({ width: 1920, height: 1080 }),
});

/** Raíz de las capturas del manual dentro del contenedor: equivale a `refaccionarias-platform/docs/manual-usuario`. */
export const RAIZ = '/fotos/manual-usuario';

/** `NN-<pantalla>-<estado>` de la guía de estilo: dos cifras, guion y palabras en minúsculas sin acentos unidas por guiones. */
export const FORMA_DE_NOMBRE = /^\d{2}-[a-z0-9]+(?:-[a-z0-9]+)*$/;
const FORMA_DE_CARPETA = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;

/** Cuánto se espera, como mucho, a que la pantalla deje de cargar. */
export const ESPERA_MAXIMA_MS = 15_000;

/** Lo que se tomó en esta corrida, en orden: el recorrido `manual` lo entrega al orquestador. */
export const registro = [];

/** El nombre sin `.png` (las fichas lo escriben con la extensión): `01-venta-vacia.png` → `01-venta-vacia`. */
export const sinExtension = (nombre) => String(nombre ?? '').replace(/\.png$/i, '');

/** Carpeta de salida: el nombre de la carpeta del capítulo (`existencias`) o una ruta absoluta, que se usa tal cual. */
export function carpetaDeImagenes(carpeta, raiz = RAIZ) {
  const c = String(carpeta ?? '');
  // `isAbsolute` y no `startsWith('/')`: las pruebas también corren en Windows (`C:\…`).
  if (isAbsolute(c)) return c.replace(/[\\/]+$/, '');
  if (!FORMA_DE_CARPETA.test(c))
    throw new Error(
      `capturaManual: carpeta «${c}» no válida (la carpeta del capítulo, como «existencias»)`,
    );
  return `${raiz}/${c}/imagenes`;
}

/** `/existencias/conteos/:id` → expresión que acepta `/existencias/conteos/<lo que sea>`; sin consulta ni barra final. */
export function rutaCoincide(ruta, direccion) {
  const camino = new URL(direccion, 'http://x').pathname.replace(/\/+$/, '') || '/';
  const patron = String(ruta)
    .replace(/\/+$/, '')
    .split('/')
    .map((parte) =>
      parte.startsWith(':') ? '[^/]+' : parte.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'),
    )
    .join('/');
  return new RegExp(`^${patron || '/'}$`).test(camino);
}

/** Ancho y alto de un PNG, leídos de su cabecera (IHDR): sin dependencias. */
export function medidasDePng(buffer) {
  const firma = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
  if (!buffer || buffer.length < 24 || firma.some((b, i) => buffer[i] !== b)) return null;
  return { ancho: buffer.readUInt32BE(16), alto: buffer.readUInt32BE(20) };
}

const ESTILO_SIN_CURSOR = 'captura-manual-sin-cursor';

/**
 * Toma una captura del manual de la página `p` (ya abierta, con sesión y en la pantalla que se quiere).
 *
 * - `perfil`: `escritorio` (1366×768, por omisión) o `escritorio-grande` (1920×1080).
 * - `ruta`: la ruta de la aplicación que debe estar a la vista (`/existencias/saldos`, `/existencias/conteos/:id`); no se abre:
 *   si la página está en otra, la captura falla (la pantalla no se alcanzó con clics). Sin `ruta` no se comprueba.
 * - `nombre`: `NN-<pantalla>-<estado>`, con o sin `.png`.
 * - `carpeta`: la carpeta del capítulo dentro del manual (`existencias`, `caja`…) o una ruta absoluta.
 *
 * Devuelve `{ archivo, texto, ancho, alto, bytes }` y lo anota en `registro`.
 */
/**
 * Condición del paso 2 de `capturaManual` (IT-1323): `true` cuando no queda nada cargando a la vista. Lo que está dentro de un
 * elemento `inert` o con `aria-hidden="true"` (el fondo de un cuadro o de la pantalla de bloqueo) no cuenta; todo lo demás se
 * espera igual que antes. `waitForFunction` la manda tal cual a la página, así que no usa nada de fuera; en Node se prueba
 * pasándole un documento de mentira.
 */
export function nadaCargando(doc = document) {
  const OCULTO = '[inert],[aria-hidden="true"]';
  const CARGANDO = /(^|\s)Cargando\b/;
  // Lo de siempre primero: si no hay nada cargando en toda la página, no hace falta ver qué está en el fondo.
  if (!doc.querySelector('[aria-busy="true"]') && !CARGANDO.test(doc.body?.innerText ?? ''))
    return true;
  const ocupado = [...doc.querySelectorAll('[aria-busy="true"]')].some((e) => !e.closest(OCULTO));
  if (ocupado) return false;
  // «Cargando» a la vista: se baja solo por las ramas cuyo texto lo dice y se descartan las que están en el fondo.
  const aLaVista = (el) => {
    if (el.matches(OCULTO)) return false;
    if (!CARGANDO.test(el.innerText ?? '')) return false;
    let soloEnElFondo = false;
    for (const hijo of el.children) {
      if (aLaVista(hijo)) return true;
      if (CARGANDO.test(hijo.innerText ?? '')) soloEnElFondo = true;
    }
    if (!soloEnElFondo) return true; // el texto es del propio elemento (o va repartido entre hijos): cuenta, como antes
    const propio = [...el.childNodes]
      .filter((n) => n.nodeType === 3)
      .map((n) => n.textContent)
      .join(' ');
    return CARGANDO.test(propio);
  };
  return !(doc.body && aLaVista(doc.body));
}

export async function capturaManual(p, { perfil = 'escritorio', ruta, nombre, carpeta } = {}) {
  const medida = PERFILES[perfil];
  if (!medida) throw new Error(`capturaManual: perfil «${perfil}» desconocido`);
  const base = sinExtension(nombre);
  if (!FORMA_DE_NOMBRE.test(base))
    throw new Error(`capturaManual: nombre «${nombre}» no sigue NN-<pantalla>-<estado>`);
  const dir = carpetaDeImagenes(carpeta);
  if (ruta && !rutaCoincide(ruta, p.url()))
    throw new Error(
      `capturaManual ${base}: la página está en ${new URL(p.url(), 'http://x').pathname} y no en ${ruta}`,
    );

  // 1. El tamaño del perfil y solo tema claro (la clase del elemento raíz, como el selector de tema y `foto` de lib.mjs).
  const actual = p.viewportSize?.();
  if (!actual || actual.width !== medida.width || actual.height !== medida.height)
    await p.setViewportSize({ width: medida.width, height: medida.height });
  await p.emulateMedia?.({ colorScheme: 'light', reducedMotion: 'reduce' });
  const cambioDeTema = await p.evaluate(() => {
    const l = document.documentElement.classList;
    const antes = l.contains('theme-light') && !l.contains('theme-dark');
    l.remove('theme-dark');
    l.add('theme-light');
    return !antes;
  });
  if (cambioDeTema) await p.waitForTimeout(700); // las transiciones de color terminan

  // 2. Nada cargando: red quieta, ningún `aria-busy` y ningún «Cargando…» a la vista (sin contar el fondo `inert` o
  // `aria-hidden`, IT-1323); las letras ya cargadas.
  await p.waitForLoadState('networkidle', { timeout: ESPERA_MAXIMA_MS }).catch(() => {});
  try {
    await p.waitForFunction(nadaCargando, undefined, { timeout: ESPERA_MAXIMA_MS });
  } catch {
    throw new Error(`capturaManual ${base}: la pantalla siguió cargando`);
  }
  await p.evaluate(() => document.fonts?.ready.then(() => true));

  // 3. Sin cursor de texto ni puntero; el desborde se revisa con la misma función que los demás recorridos.
  await p.evaluate((id) => {
    if (document.getElementById(id)) return;
    const e = document.createElement('style');
    e.id = id;
    e.textContent =
      '*, *::before, *::after { caret-color: transparent !important; cursor: none !important; }';
    document.head.appendChild(e);
  }, ESTILO_SIN_CURSOR);
  const lib = await import('./lib.mjs');
  await lib.sinDesbordeHorizontal(p, `manual ${carpeta}/${base}`);

  // 4. La imagen y, junto a ella, el texto visible.
  await mkdir(dir, { recursive: true });
  const archivo = join(dir, `${base}.png`);
  const imagen = await p.screenshot({ animations: 'disabled', caret: 'hide' });
  await writeFile(archivo, imagen);
  const texto = await p.evaluate(() => document.body?.innerText ?? '');
  await writeFile(join(dir, `${base}.txt`), texto.endsWith('\n') ? texto : texto + '\n');
  await p.evaluate((id) => document.getElementById(id)?.remove(), ESTILO_SIN_CURSOR);

  const medidas = medidasDePng(imagen) ?? { ancho: 0, alto: 0 };
  const hecha = {
    carpeta: String(carpeta),
    nombre: base,
    perfil,
    ruta: ruta ?? null,
    archivo,
    ...medidas,
    bytes: imagen?.length ?? 0,
    texto,
  };
  registro.push(hecha);
  return hecha;
}
