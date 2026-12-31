// Guion del capítulo de PRIMEROS PASOS del recorrido «manual» (IT-1312; DEC-345): capturas de los capítulos `primeros-pasos/` y
// `configuracion/` del manual de usuario. Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo que necesita
// (la persona nueva con su contraseña temporal y la nueva, el supervisor, el filtro de comandos, el motivo y los avisos) lo deja
// `manual-primeros-pasos.mjs` (`preparar`).
//
// Primeros pasos: `encargado1` abre el sistema en una computadora sin sesión (contexto propio: la pantalla de inicio de sesión no
// se ve con `entrar`, que ya entra), escribe su usuario y su contraseña temporal (los campos de contraseña solo muestran puntos y
// su valor no está en el texto de la captura), cambia la contraseña en el cuadro que aparece y recorre Existencias, Inicio, los
// comandos, los avisos y el bloqueo de pantalla, con clics. `page.goto` solo abre la dirección al principio.
// Configuración: el supervisor (copia del Administrador de empresa) abre cada pestaña de Administración y la fotografía sin
// cambiar nada (las demás capturas del manual dependen de esos parámetros, módulos y series).
//
// `07-pc-no-autorizada`: la terminal del recorrido es la de desarrollo, que la API no suspende ni revoca. Para que el servidor
// responda lo que responde a una PC que no reconoce, una sesión aparte de `encargado1` presenta otra identidad de PC
// (`X-Dispositivo` distinto) y abre una sección: el servidor rechaza la petición (403 de terminal no autorizada) y aparece el
// aviso del producto, a media sesión. Ese 403 se espera solo alrededor de ese paso (`observado.esperadoConsola`), como el del
// cambio de contraseña obligatorio. La terminal del recorrido no cambia.
//
// Apagadas con su motivo (`ESPERAN_FICHA`): `08-modulo-no-disponible` (la terminal de desarrollo abre todos los módulos: hace falta
// una PC con un tipo que no admita uno, como el recorrido `equipo`), `05-licencia` (el entorno no tiene llaves raíz de licencia:
// ninguna licencia se instala) y `06-versiones-en-espera` (una versión en espera llega del central, que el recorrido no tiene).
// Sus pasos quedan escritos para encenderlas cuando el entorno lo permita.
//
// IT-1407: con `--capitulo primeros-pasos` (solo ese) la copia lleva `pcConParDeClaves` y `preparar` deja en `siembra.pc` una PC
// de tipo almacén, que no admite Venta. Con la bandera la aplicación pide activar la computadora antes de iniciar sesión, así que
// esa corrida toma SOLO `08-modulo-no-disponible` (`CON_PC`): el navegador se activa como esa PC, entra el supervisor y abre Venta
// a mano. Las demás capturas del capítulo se toman en la corrida sin la bandera y no cambian. No importa `playwright-core` ni `lib.mjs` al cargarse,
// para probarlo en Node (`manual-primeros-pasos.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';
import { activarComoPc } from './manual-administracion.mjs';

const PP = 'primeros-pasos';
const CFG = 'configuracion';

/**
 * Las capturas del capítulo, en el orden de la ficha IT-1312 (carpeta, nombre, ruta y el texto alternativo con que la cita su
 * capítulo). La ruta es la de la página que queda a la vista: un cuadro, un panel o la ventana de comandos no la cambian.
 */
export const CAPTURAS = Object.freeze(
  [
    [
      PP,
      '01-inicio-sesion',
      '/',
      'Pantalla para iniciar sesión con los campos de usuario y contraseña',
    ],
    [PP, '02-cambio-de-contrasena', '/', 'Cuadro para cambiar la contraseña'],
    [PP, '03-inicio-tablero', '/', 'Pantalla Inicio con indicadores y accesos rápidos'],
    [PP, '04-riel-y-encabezado', '/existencias/saldos', 'Menú de la izquierda y barra superior'],
    [PP, '05-paleta-de-comandos', '/', 'Ventana de comandos con la lista filtrada'],
    [PP, '06-avisos', '/', 'Panel de avisos'],
    [PP, '07-pc-no-autorizada', '/existencias/saldos', 'Aviso de PC no autorizada'],
    [PP, '08-modulo-no-disponible', '/modulo-no-admitido', 'Aviso de que la PC no abre ese módulo'],
    [PP, '09-pantalla-bloqueada', '/', 'Pantalla bloqueada'],
    [
      CFG,
      '01-parametros',
      '/administracion/parametros',
      'Lista de parámetros con su valor efectivo y su nivel',
    ],
    [
      CFG,
      '02-motivos',
      '/administracion/catalogos',
      'Catálogos generales con el catálogo de motivos',
    ],
    [CFG, '03-series', '/administracion/series', 'Series de folios de la sucursal'],
    [CFG, '04-modulos', '/administracion/modulos', 'Lista de módulos con su estado y dependencias'],
    [CFG, '05-licencia', '/administracion/licencia', 'Licencia instalada con sus derechos'],
    [
      CFG,
      '06-versiones-en-espera',
      '/administracion/versiones-en-espera',
      'Versiones de precios en espera',
    ],
  ].map(([carpeta, nombre, ruta, alt, extra = {}]) =>
    Object.freeze({ carpeta, nombre, ruta, alt, daga: false, ...extra }),
  ),
);

/** Las capturas † que el coordinador aprobó por escrito (nombres de `CAPTURAS`). La ficha IT-1312 no tiene ninguna †. */
export const DAGA_CON_VISTO_BUENO = Object.freeze([]);

/**
 * Capturas que esperan otra ficha antes de tomarse (nombre → por qué): la pantalla existe, pero el estado que describe el
 * capítulo no se alcanza en el entorno del recorrido `manual`. Se apagan aquí en lugar de fotografiar otro estado.
 */
export const ESPERAN_FICHA = Object.freeze({
  '08-modulo-no-disponible':
    'la terminal de desarrollo del recorrido abre todos los módulos: se toma en la corrida con pcConParDeClaves (--capitulo primeros-pasos), en una PC de almacén (IT-1407)',
  '05-licencia':
    'el entorno del recorrido no tiene llaves raíz de licencia: ninguna licencia se instala y la pantalla dice «Sin licencia»',
  '06-versiones-en-espera':
    'una versión de precios en espera llega del central, que el entorno del recorrido no tiene: la lista sale vacía',
});

/** Las capturas que se toman en esta corrida, en orden. */
export function capturasHabilitadas({ daga = DAGA_CON_VISTO_BUENO, esperan = ESPERAN_FICHA } = {}) {
  return CAPTURAS.filter(
    (x) => (!x.daga || daga.includes(x.nombre)) && !Object.hasOwn(esperan, x.nombre),
  );
}

/** IT-1407: lo único que se toma con la bandera de PCs (`siembra.pc`). */
export const CON_PC = Object.freeze(['08-modulo-no-disponible']);

/**
 * Las capturas de la corrida: con la bandera de PCs, solo las de `CON_PC`; sin ella, las habilitadas (08 sigue en
 * `ESPERAN_FICHA` con su motivo).
 */
export function capturasDeLaCorrida({ pcConParDeClaves = false, daga, esperan } = {}) {
  if (pcConParDeClaves) return CAPTURAS.filter((x) => CON_PC.includes(x.nombre));
  return capturasHabilitadas({ daga, esperan });
}

/** Las que quedan pendientes (preparadas y apagadas), con su motivo. */
export function capturasPendientes({ daga = DAGA_CON_VISTO_BUENO, esperan = ESPERAN_FICHA } = {}) {
  return CAPTURAS.filter(
    (x) => (x.daga && !daga.includes(x.nombre)) || Object.hasOwn(esperan, x.nombre),
  ).map((x) => ({
    carpeta: x.carpeta,
    nombre: x.nombre,
    motivo: Object.hasOwn(esperan, x.nombre)
      ? esperan[x.nombre]
      : '† espera el visto bueno del coordinador',
  }));
}

/** La identidad de PC que presenta la sesión de `07-pc-no-autorizada`: ninguna PC de la sucursal la tiene. */
export const OTRA_PC = 'pc-de-mostrador-sin-autorizar-0000000000000000';

/** El 403 de la terminal no autorizada y el del cambio de contraseña obligatorio, como los escribe la consola. */
export const CONSOLA_403 = /\b403 \(Forbidden\)/;

// ——— Ayudas de pantalla ———

/** Las filas de datos de una `ui-tabla`. */
const filas = (zona) => zona.locator('[role=row].fila:not(.encabezado)');

/**
 * Una computadora sin sesión: contexto propio, con el mismo registro de consola y red que `entrar` de `lib.mjs` (que no sirve
 * aquí: entra). La consola descuenta lo mismo que `entrar`: el 404 y el 428 del flujo y lo que diga `observado.esperadoConsola`.
 */
async function abrirSinSesion(navegador, nombre, lib) {
  const { base, deDonde, observado, registrar } = lib;
  const ctx = await navegador.newContext({
    viewport: { width: 1366, height: 768 },
    locale: 'es-MX',
  });
  const p = await ctx.newPage();
  p.on('console', (m) => {
    if (
      m.type() === 'error' &&
      !/\b404 \(Not Found\)|\b428 \(Precondition Required\)/.test(m.text()) &&
      !(observado.esperadoConsola && observado.esperadoConsola.test(m.text()))
    )
      observado.consola.push({ quien: nombre, texto: m.text().slice(0, 300), url: deDonde(m) });
  });
  p.on('pageerror', (e) =>
    observado.consola.push({ quien: nombre, texto: 'pageerror: ' + String(e).slice(0, 300) }),
  );
  p.on('response', (r) => {
    const u = r.url().replace(base, '');
    observado.ultimas.push(`${nombre} ${r.request().method()} ${r.status()} ${u.slice(0, 140)}`);
    if (observado.ultimas.length > 400) observado.ultimas.splice(0, 200);
    if (r.status() >= 500) observado.http5xx.push({ quien: nombre, estado: r.status(), url: u });
    if (r.status() === 404 && !/\/pos\/turnos\/actual$/.test(u))
      observado.respuestas404.push({ quien: nombre, url: u });
  });
  registrar(nombre, p);
  await p.goto(base + '/');
  return { ctx, p };
}

/**
 * Lo que se recorre. `tomar(p, nombre)` captura si la captura está habilitada y devuelve si lo hizo; cada paso de pantalla se
 * salta entero si ninguna de sus capturas está habilitada. `lib` se pasa desde fuera (en las pruebas, de mentira), y
 * `capturas` también.
 */
export async function recorrerPrimerosPasos({
  navegador,
  siembra: s,
  datos,
  lib,
  capturas = capturasDeLaCorrida({ pcConParDeClaves: Boolean(s.pc) }),
}) {
  const { entrar, irA, paso, observado } = lib;
  const habilitadas = new Map(capturas.map((x) => [x.nombre, x]));
  datos.habilitadas = [...habilitadas.keys()];
  datos.capturadas = [];
  const hay = (...nombres) => nombres.some((n) => habilitadas.has(n));
  const tomar = async (p, nombre) => {
    const x = CAPTURAS.find((y) => y.nombre === nombre);
    if (!x) throw new Error(`Captura desconocida en el guion: ${nombre}`);
    if (!habilitadas.has(nombre)) return false;
    await capturaManual(p, { perfil: 'escritorio', ruta: x.ruta, nombre, carpeta: x.carpeta });
    datos.capturadas.push(nombre);
    return true;
  };
  const E = s.encargado;
  const conEncargado = { acceso: E.acceso, contrasena: E.nueva };

  // IT-1407: con la bandera de PCs, solo el módulo que la PC no abre, en una PC de almacén activada en el navegador.
  if (s.pc) {
    if (!hay('08-modulo-no-disponible')) return;
    let entrada;
    await paso('manual primeros pasos: el navegador se activa como una PC de almacén', async () => {
      entrada = await activarComoPc(navegador, s.pc, { base: lib.base, registrar: lib.registrar });
      datos.pcActivada = s.pc.nombre;
    });
    await paso('manual primeros pasos: módulo que la PC no abre', async () => {
      const m = await entrar(entrada, 'supervisor-almacen', s.supervisor);
      // La dirección escrita a mano, sin recargar (recargar perdería la sesión), como en el recorrido `equipo`.
      await m.p.evaluate(() => {
        history.pushState({}, '', '/venta');
        dispatchEvent(new PopStateEvent('popstate'));
      });
      await m.p.waitForURL((u) => rutaCoincide('/modulo-no-admitido', u.href));
      await m.p.locator('app-modulo-no-admitido ui-estado-vacio').waitFor();
      await tomar(m.p, '08-modulo-no-disponible');
      await m.ctx.close();
    });
    return;
  }

  // ——— Primeros pasos: la primera entrada de `encargado1`, en una computadora sin sesión ———
  const primera = await abrirSinSesion(navegador, 'encargado', lib);
  const p = primera.p;

  await paso('manual primeros pasos: iniciar sesión y cambiar la contraseña', async () => {
    const tarjeta = p.locator('app-inicio-sesion');
    await tarjeta.getByRole('heading', { name: 'Iniciar sesión', exact: true }).waitFor();
    await tarjeta.getByLabel('Usuario', { exact: true }).fill(E.acceso);
    await tarjeta.getByLabel('Contraseña', { exact: true }).fill(E.temporal);
    await tomar(p, '01-inicio-sesion');
    // Con la contraseña temporal, el servidor responde 403 «debe cambiar la contraseña» a lo que pide la pantalla de atrás
    // hasta que se cambia: es el flujo, no un error.
    observado.esperadoConsola = CONSOLA_403;
    await tarjeta.getByRole('button', { name: 'Entrar', exact: true }).click();
    const d = p.getByRole('dialog', { name: 'Cambie su contraseña', exact: true });
    await d.waitFor();
    await d.getByLabel('Contraseña actual', { exact: true }).fill(E.temporal);
    await d.getByLabel('Contraseña nueva', { exact: true }).fill(E.nueva);
    await d.getByLabel('Repita la contraseña nueva', { exact: true }).fill(E.nueva);
    await tomar(p, '02-cambio-de-contrasena');
    await d.getByRole('button', { name: 'Cambiar contraseña', exact: true }).click();
    await d.waitFor({ state: 'detached' });
    await p.waitForLoadState('networkidle').catch(() => {});
    observado.esperadoConsola = null;
  });

  await paso('manual primeros pasos: menú de la izquierda y barra superior', async () => {
    // Una sección del menú (así Inicio se vuelve a abrir completo, ya con la contraseña cambiada).
    await irA(p, 'Existencias');
    await p.waitForURL((u) => rutaCoincide('/existencias/saldos', u.href));
    await filas(p.locator('app-existencias')).first().waitFor();
    await tomar(p, '04-riel-y-encabezado');
  });

  await paso('manual primeros pasos: Inicio, comandos y avisos', async () => {
    if (!hay('03-inicio-tablero', '05-paleta-de-comandos', '06-avisos')) return;
    await irA(p, 'Inicio');
    await p.waitForURL((u) => rutaCoincide('/', u.href));
    const tablero = p.locator('app-tablero-de-inicio');
    await tablero.locator('h1').waitFor();
    await tablero.locator('[data-accesos]').waitFor();
    // «Revisando…» mientras carga lo que pide atención: se espera a que diga lo que hay (o que nada lo pide).
    await tablero.locator('[data-atencion], [data-sin-atencion]').first().waitFor();
    await p.getByRole('heading', { name: 'Mis pendientes', exact: true }).waitFor();
    await tomar(p, '03-inicio-tablero');

    if (hay('05-paleta-de-comandos')) {
      await p.locator('header.barra-superior button.comandos').click();
      const paleta = p.locator('app-paleta-comandos');
      await paleta.getByRole('combobox').fill(s.filtroDeComandos);
      await paleta.getByRole('option').first().waitFor();
      await tomar(p, '05-paleta-de-comandos');
      await p.keyboard.press('Escape');
      await paleta.waitFor({ state: 'detached' });
    }

    if (hay('06-avisos')) {
      await p.locator('[data-campana]').click();
      const bandeja = p.locator('app-bandeja-de-avisos');
      for (const titulo of s.avisos)
        await bandeja.locator('[data-aviso]').filter({ hasText: titulo }).first().waitFor();
      await tomar(p, '06-avisos');
      await p.keyboard.press('Escape');
      await bandeja.waitFor({ state: 'detached' });
    }
  });

  await paso('manual primeros pasos: bloquear la pantalla y volver', async () => {
    if (!hay('09-pantalla-bloqueada')) return;
    await p.getByRole('button', { name: 'Bloquear pantalla', exact: true }).click();
    const d = p.getByRole('dialog', { name: 'Pantalla bloqueada', exact: true });
    await d.waitFor();
    await tomar(p, '09-pantalla-bloqueada');
    await d.getByLabel('Contraseña', { exact: true }).fill(E.nueva);
    await d.getByRole('button', { name: 'Desbloquear', exact: true }).click();
    await d.waitFor({ state: 'detached' });
  });
  await primera.ctx.close();

  // ——— Configuración de la sucursal: el supervisor, sin cambiar nada ———
  const conf = hay('01-parametros', '02-motivos', '03-series', '04-modulos', '05-licencia');
  if (conf || hay('06-versiones-en-espera')) {
    const sp = (await entrar(navegador, 'supervisor', s.supervisor)).p;
    /** Administración > subsección (pestaña o «Más opciones»), con clics, y espera a estar en su ruta. */
    const ir = async (subseccion, ruta) => {
      await irA(sp, 'Administración', subseccion);
      await sp.waitForURL((u) => rutaCoincide(ruta, u.href));
    };

    await paso('manual configuración: parámetros', async () => {
      if (!hay('01-parametros')) return;
      await ir('Parámetros', '/administracion/parametros');
      await filas(sp.locator('app-parametros')).first().waitFor();
      await tomar(sp, '01-parametros');
    });

    await paso('manual configuración: catálogo de motivos', async () => {
      if (!hay('02-motivos')) return;
      await ir('Catálogos', '/administracion/catalogos');
      const pagina = sp.locator('app-catalogos');
      await pagina
        .getByRole('radiogroup', { name: 'Catálogo', exact: true })
        .getByRole('radio', { name: 'Motivos', exact: true })
        .click();
      await filas(pagina).filter({ hasText: s.motivo }).first().waitFor();
      await tomar(sp, '02-motivos');
    });

    await paso('manual configuración: series de folios', async () => {
      if (!hay('03-series')) return;
      await ir('Series de folios', '/administracion/series');
      await filas(sp.locator('app-series')).first().waitFor();
      await tomar(sp, '03-series');
    });

    await paso('manual configuración: módulos', async () => {
      if (!hay('04-modulos')) return;
      await ir('Módulos', '/administracion/modulos');
      await sp.locator('app-modulos [data-modulo]').first().waitFor();
      await tomar(sp, '04-modulos');
    });

    await paso('manual configuración: licencia', async () => {
      if (!hay('05-licencia')) return;
      await ir('Licencia', '/administracion/licencia');
      await sp.locator('app-licencia [data-derechos]').waitFor();
      await tomar(sp, '05-licencia');
    });

    await paso('manual configuración: versiones en espera', async () => {
      if (!hay('06-versiones-en-espera')) return;
      await ir('Versiones en espera', '/administracion/versiones-en-espera');
      await sp.locator('app-versiones-en-espera [data-version]').first().waitFor();
      await tomar(sp, '06-versiones-en-espera');
    });
  }

  // ——— Al final, en sesiones aparte: lo que deja la sesión sin poder seguir ———
  await paso('manual primeros pasos: PC no autorizada', async () => {
    if (!hay('07-pc-no-autorizada')) return;
    const otra = await entrar(navegador, 'encargado-otra-pc', conEncargado);
    // Desde aquí la sesión presenta otra identidad de PC: el servidor la rechaza (403) y la pantalla lo dice.
    await otra.p.route('**/api/v1/**', (r) =>
      r.continue({ headers: { ...r.request().headers(), 'x-dispositivo': OTRA_PC } }),
    );
    observado.esperadoConsola = CONSOLA_403;
    try {
      await irA(otra.p, 'Existencias');
      await otra.p.waitForURL((u) => rutaCoincide('/existencias/saldos', u.href));
      await otra.p
        .getByRole('dialog', { name: 'Esta PC no está autorizada', exact: true })
        .waitFor();
      await tomar(otra.p, '07-pc-no-autorizada');
      await otra.ctx.close();
    } finally {
      observado.esperadoConsola = null;
    }
  });

  // La terminal de desarrollo abre todos los módulos: 08 solo se toma con la PC de almacén (arriba).
  if (hay('08-modulo-no-disponible'))
    throw new Error(
      'Manual primeros pasos: la captura 08 pide la PC de almacén sembrada (siembra.pc)',
    );
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerPrimerosPasos({ navegador, siembra, datos, lib });
}
