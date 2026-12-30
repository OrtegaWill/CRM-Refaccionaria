// Guion «movil» (IT-1128): capturas de `/autorizar-equipo` en teléfono y tableta para la guía de móviles (IT-856). Corre DENTRO
// del contenedor de Playwright (ver `guion.mjs`): la copia de la aplicación lleva `pcConParDeClaves` encendida y `movil.mjs` del
// orquestador sembró un código de un solo uso por perfil y levantó una segunda copia con la bandera apagada. Solo mira y anota;
// las comprobaciones contra la API y la base las hace `movil.mjs`. Las capturas son de la página (nunca del sistema operativo).
//
// `capturar` y `PERFILES` no son de esta pantalla: sirven para cualquier ruta y perfil (después, los manuales por módulo). Este
// archivo no importa `playwright-core` ni `lib.mjs` al cargarse, para poder probarlo en Node (`movil.prueba.mjs`).
import { mkdir } from 'node:fs/promises';

const IOS = '17_5';
const SAFARI = `Version/17.5 Mobile/15E148 Safari/604.1`;
const WEBKIT = 'AppleWebKit/605.1.15 (KHTML, like Gecko)';
// Cadenas de agente reducidas (sin modelo de aparato): la pantalla decide por ellas qué mostrar (`detectarEquipo`).
const ANDROID = 'Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko)';

/**
 * Los tres aparatos de la guía. `motor` es el navegador de Playwright que lo abre; `contexto` va tal cual a `newContext`;
 * `agenteOtroNavegador` es el mismo aparato con un navegador que no es el suyo (Chrome en iPhone, Samsung Internet en Android).
 */
export const PERFILES = {
  iphone: {
    motor: 'webkit',
    contexto: {
      viewport: { width: 390, height: 844 },
      deviceScaleFactor: 3,
      isMobile: true,
      hasTouch: true,
      userAgent: `Mozilla/5.0 (iPhone; CPU iPhone OS ${IOS} like Mac OS X) ${WEBKIT} ${SAFARI}`,
    },
    agenteOtroNavegador: `Mozilla/5.0 (iPhone; CPU iPhone OS ${IOS} like Mac OS X) ${WEBKIT} CriOS/126.0.6478.54 Mobile/15E148 Safari/604.1`,
  },
  android: {
    motor: 'chromium',
    contexto: {
      viewport: { width: 412, height: 915 },
      deviceScaleFactor: 2.625,
      isMobile: true,
      hasTouch: true,
      userAgent: `${ANDROID} Chrome/126.0.0.0 Mobile Safari/537.36`,
    },
    agenteOtroNavegador: `${ANDROID} SamsungBrowser/25.0 Chrome/121.0.0.0 Mobile Safari/537.36`,
  },
  // Tableta vertical: un iPad con Safari (un iPad de hoy se presenta como iPad o como Mac con pantalla táctil).
  tableta: {
    motor: 'webkit',
    contexto: {
      viewport: { width: 820, height: 1180 },
      deviceScaleFactor: 2,
      isMobile: true,
      hasTouch: true,
      userAgent: `Mozilla/5.0 (iPad; CPU OS ${IOS} like Mac OS X) ${WEBKIT} ${SAFARI}`,
    },
    agenteOtroNavegador: `Mozilla/5.0 (iPad; CPU OS ${IOS} like Mac OS X) ${WEBKIT} CriOS/126.0.6478.54 Mobile/15E148 Safari/604.1`,
  },
};

/** Lo común a toda captura: idioma, zona, tema claro y sin animaciones, para que dos corridas den la misma pantalla. */
export const CONTEXTO_COMUN = {
  locale: 'es-MX',
  timezoneId: 'America/Mexico_City',
  colorScheme: 'light',
  reducedMotion: 'reduce',
};

/** Las pantallas del recorrido, en orden: el número de la captura es su posición. */
export const PANTALLAS = [
  'entrada', // 1. el campo del código, vacío
  'codigo-no-valido', // 2. código equivocado: el mensaje fijo, sin decir la causa
  'entrega', // 3. la contraseña (de la prueba) mostrada una vez y el enlace de la única descarga
  'tras-cerrar', // 4. después de «Ya la anoté, cerrar»: sin contraseña
  'otro-navegador', // 5. iPhone o iPad fuera de Safari; Android fuera de Chrome (con «Copiar dirección»)
  'sin-bandera', // 6. con `pcConParDeClaves` apagada no aparece la pantalla
];

/** `NN-<perfil>-<pantalla>`, sin extensión. */
export const nombreDeCaptura = (numero, perfil, pantalla) =>
  `${String(numero).padStart(2, '0')}-${perfil}-${pantalla}`;

/** Todas las capturas que deja el recorrido, perfil por perfil. */
export const capturasEsperadas = () =>
  Object.keys(PERFILES).flatMap((perfil) =>
    PANTALLAS.map((pantalla, i) => nombreDeCaptura(i + 1, perfil, pantalla)),
  );

/** Carpeta de las capturas dentro del contenedor (`/fotos` es `--capturas`): la misma ruta que `refaccionarias-platform/docs`. */
export const CARPETA = '/fotos/guias/imagenes';

/**
 * Toma una captura de la página tal como se ve en el perfil. Reutilizable para cualquier ruta.
 *
 * - `perfil`: una entrada de `PERFILES` (u otro objeto con `motor` y `contexto`).
 * - `ruta`: la ruta de la aplicación que se abre (`/autorizar-equipo`); se abre solo si no se da `pagina`.
 * - `nombre`: el nombre del archivo, sin `.png`.
 * - `carpeta`: dónde se escribe.
 * - `navegadores`: `{ chromium, webkit }` ya lanzados; `base`: el origen de la aplicación.
 * - `pagina`: una página ya abierta con ese perfil, para seguir en ella sin volver a abrir la ruta.
 * - `pasos(p)`: lo que se hace antes de la captura (escribir, pulsar, esperar).
 * - `agente`: otra cadena de agente para el mismo aparato; `alAbrir(p)`: se llama con la página nueva antes de ir a la ruta.
 *
 * Devuelve `{ pagina, archivo }`; quien llama cierra el contexto (`pagina.context().close()`).
 */
export async function capturar({
  perfil,
  ruta,
  nombre,
  carpeta,
  navegadores,
  base = '',
  pagina,
  pasos,
  agente,
  alAbrir,
}) {
  let p = pagina;
  if (!p) {
    const navegador = navegadores?.[perfil.motor];
    if (!navegador) throw new Error(`No hay navegador «${perfil.motor}» para la captura ${nombre}`);
    const ctx = await navegador.newContext({
      ...CONTEXTO_COMUN,
      ...perfil.contexto,
      ...(agente ? { userAgent: agente } : {}),
    });
    p = await ctx.newPage();
    if (alAbrir) await alAbrir(p);
    await p.goto(base + ruta);
  }
  if (pasos) await pasos(p);
  // Las letras cargadas y nada en movimiento: sin esto una captura puede salir con la fuente de respaldo.
  await p.evaluate(() => document.fonts?.ready.then(() => true));
  await mkdir(carpeta, { recursive: true });
  const archivo = `${carpeta}/${nombre}.png`;
  await p.screenshot({ path: archivo, animations: 'disabled', caret: 'hide' });
  return { pagina: p, archivo };
}

// ——— El recorrido de `/autorizar-equipo` ———

const RUTA = '/autorizar-equipo';
// Textos de `syn.mensajes.ts` (IT-855); la pantalla no se cambia aquí.
const CODIGO_NO_VALIDO = 'El código no es válido o ya venció. Pida uno nuevo.';
const FUERA_DE_SAFARI = 'En este iPhone el sistema se abre con Safari.';
const FUERA_DE_CHROME = 'Abra esta página en Chrome para autorizar este equipo.';
const UNA_SOLA_VEZ = 'La contraseña se muestra una sola vez';
/** Alfabeto de `CertificadoDeMovil` (IT-854): 16 caracteres, sin los que se confunden. */
const FORMA_DE_CONTRASENA = /^[A-HJ-NP-Za-km-np-z2-9]{16}$/;
const FORMA_DE_DESCARGA = /^\/api\/v1\/syn\/activacion\/movil\/[0-9A-F]{64}$/;

let R;
const caso = (nombre, ok, detalle = '') =>
  R.casos.push({ nombre, ok: Boolean(ok), detalle: ok ? '' : String(detalle).slice(0, 600) });

/** Consola y red de una página, como `entrar` de `lib.mjs`; el 422 del código equivocado es parte del recorrido. */
function vigilar(lib, p, quien) {
  const { observado, deDonde, base, registrar } = lib;
  registrar(quien, p);
  p.on('console', (m) => {
    // Como en `entrar`: un 404 de red no cuenta en la consola (se anota aparte, abajo).
    const esperado =
      /\b404 \(Not Found\)/.test(m.text()) ||
      // Pantalla 6: con la bandera apagada la ruta no existe y Angular lo anota (NG04002); se ve el inicio de sesión.
      (quien.endsWith('-6') && /NG04002: 'autorizar-equipo'/.test(m.text())) ||
      (/status of 422\b/.test(m.text()) &&
        /\/syn\/activacion\/movil$/.test(m.location()?.url ?? ''));
    if (m.type() === 'error' && !esperado)
      observado.consola.push({ quien, texto: m.text().slice(0, 300), url: deDonde(m) });
  });
  p.on('pageerror', (e) =>
    observado.consola.push({ quien, texto: 'pageerror: ' + String(e).slice(0, 300) }),
  );
  p.on('response', (r) => {
    const u = r
      .url()
      .replace(base, '')
      .replace(R.baseSinBandera ?? '\0', '');
    if (r.status() >= 500) observado.http5xx.push({ quien, estado: r.status(), url: u });
    if (r.status() === 404 && !/\/pos\/turnos\/actual$/.test(u))
      observado.respuestas404.push({ quien, url: u });
    // La descarga gasta el archivo: el guion nunca la pide.
    if (/\/syn\/activacion\/movil\/[0-9A-F]{64}$/.test(u)) R.descargasPedidas++;
  });
}

export async function recorrer({ navegador, siembra: s }) {
  const lib = await import('./lib.mjs');
  const { webkit } = await import('playwright-core');
  R = lib.observado.datos = {
    casos: [],
    capturas: [],
    descargasPedidas: 0,
    baseSinBandera: s.baseSinBandera,
  };
  const navegadores = { chromium: navegador, webkit: await webkit.launch() };
  const abiertas = [];
  /** `capturar` con lo de este recorrido: vigila cada página nueva, revisa el desborde y anota el archivo. */
  const foto = async (perfil, numero, opciones) => {
    const nombre = nombreDeCaptura(numero, perfil, PANTALLAS[numero - 1]);
    const r = await capturar({
      perfil: PERFILES[perfil],
      ruta: RUTA,
      nombre,
      carpeta: CARPETA,
      navegadores,
      base: lib.base,
      alAbrir: (p) => {
        abiertas.push(p);
        vigilar(lib, p, `${perfil}-${numero}`);
      },
      ...opciones,
      pasos: async (p) => {
        await opciones?.pasos?.(p);
        await lib.sinDesbordeHorizontal(p, nombre);
      },
    });
    R.capturas.push(nombre);
    return r.pagina;
  };

  const recorrerPerfil = async (perfil) => {
    const codigo = s.codigos[perfil];
    let p;
    await lib.paso(`${perfil}: 1. entrada`, async () => {
      p = await foto(perfil, 1, {
        pasos: async (q) => {
          await q.locator('app-autorizar-equipo h1', { hasText: 'Autorizar equipo' }).waitFor();
          caso(
            `${perfil}: el campo del código empieza vacío`,
            (await q.getByLabel('Código de activación').inputValue()) === '',
          );
        },
      });
    });
    const enviar = async (q, valor) => {
      await q.getByLabel('Código de activación').fill(valor);
      await q.getByRole('button', { name: 'Autorizar este equipo' }).click();
    };
    await lib.paso(`${perfil}: 2. código equivocado`, async () => {
      await foto(perfil, 2, {
        pagina: p,
        pasos: async (q) => {
          await enviar(q, s.codigoEquivocado);
          const error = q.locator('[data-error]');
          await error.waitFor();
          caso(
            `${perfil}: código equivocado, el mensaje fijo`,
            (await error.innerText()).includes(CODIGO_NO_VALIDO),
            await error.innerText(),
          );
          await q.getByRole('button', { name: 'Autorizar este equipo' }).waitFor();
          caso(
            `${perfil}: tras el rechazo el campo queda vacío`,
            (await q.getByLabel('Código de activación').inputValue()) === '',
          );
        },
      });
    });
    let contrasena = '';
    await lib.paso(`${perfil}: 3. entrega`, async () => {
      await foto(perfil, 3, {
        pagina: p,
        pasos: async (q) => {
          await enviar(q, codigo);
          await q.locator('[data-contrasena]').waitFor();
          contrasena = (await q.locator('[data-contrasena]').innerText()).trim();
          // Ni la contraseña ni la ficha de la descarga se anotan: solo su forma.
          caso(
            `${perfil}: la contraseña tiene la forma del servidor`,
            FORMA_DE_CONTRASENA.test(contrasena),
          );
          const enlace = q.locator('a.descarga');
          caso(
            `${perfil}: el enlace de descarga apunta a la única descarga`,
            FORMA_DE_DESCARGA.test((await enlace.getAttribute('href')) ?? ''),
          );
          caso(
            `${perfil}: el enlace dice «Descargar archivo»`,
            (await enlace.innerText()).trim() === 'Descargar archivo',
          );
          caso(
            `${perfil}: avisa que se muestra una sola vez`,
            (await q.locator('app-autorizar-equipo').innerText()).includes(UNA_SOLA_VEZ),
          );
        },
      });
    });
    await lib.paso(`${perfil}: 4. tras cerrar`, async () => {
      await foto(perfil, 4, {
        pagina: p,
        pasos: async (q) => {
          await q.locator('[data-cerrar]').click();
          await q.locator('[data-terminado]').waitFor();
          const queda = await q.evaluate(
            (x) =>
              document.documentElement.outerHTML.includes(x) ||
              Object.values(localStorage).some((v) => v.includes(x)) ||
              Object.values(sessionStorage).some((v) => v.includes(x)),
            contrasena,
          );
          caso(
            `${perfil}: tras cerrar, la contraseña no queda en la página ni en el almacenamiento`,
            contrasena.length > 0 && !queda,
          );
          caso(
            `${perfil}: tras cerrar vuelve el campo del código`,
            (await q.getByLabel('Código de activación').count()) === 1,
          );
        },
      });
      await p.context().close();
    });
    await lib.paso(`${perfil}: 5. otro navegador`, async () => {
      const q = await foto(perfil, 5, {
        agente: PERFILES[perfil].agenteOtroNavegador,
        pasos: async (x) => {
          const aviso = x.locator('[data-otro-navegador]');
          await aviso.waitFor();
          const android = perfil === 'android';
          caso(
            `${perfil}: otro navegador, el aviso que corresponde`,
            (await aviso.innerText()).includes(android ? FUERA_DE_CHROME : FUERA_DE_SAFARI),
            await aviso.innerText(),
          );
          caso(
            `${perfil}: otro navegador, no pide el código`,
            (await x.getByLabel('Código de activación').count()) === 0,
          );
          caso(
            `${perfil}: otro navegador, «Copiar dirección» solo en Android`,
            (await x.getByRole('button', { name: 'Copiar dirección' }).count()) ===
              (android ? 1 : 0),
          );
        },
      });
      await q.context().close();
    });
    await lib.paso(`${perfil}: 6. bandera apagada`, async () => {
      const q = await foto(perfil, 6, {
        base: s.baseSinBandera,
        pasos: async (x) => {
          await x.getByLabel('Usuario').waitFor();
          caso(
            `${perfil}: con la bandera apagada no aparece «Autorizar equipo»`,
            (await x.locator('app-autorizar-equipo').count()) === 0,
          );
        },
      });
      await q.context().close();
    });
  };

  try {
    // Una sola corrida en GitHub da las capturas: si un perfil falla, se anota y se sigue con el siguiente.
    for (const perfil of Object.keys(PERFILES)) {
      try {
        await recorrerPerfil(perfil);
      } catch (e) {
        caso(`${perfil}: el recorrido del perfil llegó al final`, false, e?.message ?? e);
      }
    }
  } finally {
    for (const p of abiertas)
      await p
        .context()
        .close()
        .catch(() => {});
    await navegadores.webkit.close();
  }
  // Lo escrito en la carpeta, con su tamaño: el orquestador no ve `/fotos` de este lado.
  const { statSync } = await import('node:fs');
  R.archivos = R.capturas.map((n) => {
    try {
      return { nombre: n, bytes: statSync(`${CARPETA}/${n}.png`).size };
    } catch {
      return { nombre: n, bytes: 0 };
    }
  });
}
